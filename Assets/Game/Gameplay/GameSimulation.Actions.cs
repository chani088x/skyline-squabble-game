using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of the action and slap keys: slaps, pulling up buildings and tanks (stories 074, 096, 097), letting go.</summary>
    public sealed partial class GameSimulation
    {
        /// <summary>
        /// The monster a slap would be at (stories 109, 121): of the standing others, one the slap reaches, in front
        /// of the slapper, first, then anyone; among those alike, the one nearest the aim. Null when nobody else
        /// stands.
        /// </summary>
        MonsterState SlapCandidate(MonsterState monster, Vector2 aim)
        {
            MonsterState best = null;
            int bestRank = -1;
            float bestScore = float.MaxValue;
            foreach (MonsterState other in Monsters)
            {
                if (other == monster || IsDown(other))
                {
                    continue;
                }

                int rank = SlapReaches(monster, other, monster.Facing) ? 1 : 0;
                float score = (other.Position - aim).sqrMagnitude;
                if (rank > bestRank || (rank == bestRank && score < bestScore))
                {
                    best = other;
                    bestRank = rank;
                    bestScore = score;
                }
            }

            return best;
        }

        bool InSlapReach(MonsterState monster, MonsterState other)
        {
            return SlapReaches(monster, other, monster.Facing);
        }

        /// <summary>
        /// Whether a slap from one monster, facing this way, reaches the other (stories 109, 121): only in front of
        /// it (within <see cref="GameConfig.SlapFrontHalfAngle"/> either side), up to
        /// <see cref="GameConfig.SlapFrontRange"/> between the middles of the bodies, wherever the aim point is; no
        /// more than <see cref="GameConfig.SlapReachHeight"/> above or below; and no standing building in between
        /// (story 101). To the sides and behind a slap reaches nobody, however near. The computer opponent asks it
        /// twice: facing its foe (would a slap reach once it has turned?) and as it faces now (does it?).
        /// </summary>
        public bool SlapReaches(MonsterState from, MonsterState to, Vector2 facing)
        {
            return InSlapFront(from, to, facing)
                && (to.Position - from.Position).magnitude <= Mathf.Max(_config.SlapRange, _config.SlapFrontRange)
                && Mathf.Abs(to.Height - from.Height) <= _config.SlapReachHeight
                && !StrikeBlocked(from, to);
        }

        /// <summary>
        /// Whether the other stands in front of the monster as a slap counts it, however far: within
        /// <see cref="GameConfig.SlapFrontHalfAngle"/> either side of where it faces now (story 121).
        /// </summary>
        public bool FacesForASlap(MonsterState from, MonsterState to)
        {
            return InSlapFront(from, to, from.Facing);
        }

        /// <summary>Whether the other stands within <see cref="GameConfig.SlapFrontHalfAngle"/> of where the monster faces.</summary>
        bool InSlapFront(MonsterState from, MonsterState to, Vector2 facing)
        {
            Vector2 toOther = to.Position - from.Position;
            if (toOther.sqrMagnitude < 0.0001f || facing.sqrMagnitude < 0.0001f)
            {
                return true;
            }

            return Vector2.Angle(facing, toOther) <= _config.SlapFrontHalfAngle;
        }

        /// <summary>
        /// True when a standing building is in the way of a slap or a hammer from one monster to the other (story
        /// 101): on the straight line between them, <see cref="GameConfig.StrikeLineHeight"/> above their feet.
        /// </summary>
        public bool StrikeBlocked(MonsterState from, MonsterState to)
        {
            FlightPath line = FlightPath.Open(from.Position, to.Position, from.Height + _config.StrikeLineHeight, to.Height + _config.StrikeLineHeight, 0f, 0f);
            return FlightBlocking.FirstBuilding(in line, 0f, _layout, _config, _isStanding, out float _) >= 0;
        }

        /// <summary>How far off a building or tank the aim point may be for the crosshair to be on it (story 096).</summary>
        float AimSlack(in MonsterInput input)
        {
            return PullRules.AimSlack(_config, input.AimLeeway);
        }

        /// <summary>
        /// True when a monster other than <paramref name="self"/> is pulling this building up (story 096: no one
        /// else can take it then). With -1, any monster.
        /// </summary>
        public bool BuildingPulledByAnother(int building, int self)
        {
            foreach (MonsterState other in Monsters)
            {
                if (other.Slot != self && other.GrabTarget == building)
                {
                    return true;
                }
            }

            return false;
        }

        void HandleAction(MonsterState monster, Vector2 aim, float aimHeight, float slack)
        {
            if (monster.IsHoldingWeapon)
            {
                UseWeapon(monster, aim, aimHeight);
                return;
            }

            if (monster.IsHoldingTank)
            {
                FireTankShot(monster, aim);
                return;
            }

            if (monster.IsHolding)
            {
                StartThrow(monster, aim);
                return;
            }

            // A building or a defence tank (story 074), whichever the aim is nearer; one of them at most.
            // A tower only while it rages (stories 081, 083, 089). The choice is PullRules', which a client
            // foreseeing its own pull makes too (story 117).
            PullRules.Choose(monster.Position, aim, slack, _layout, _config, monster.IsRaging ? _canGrabRaging : _canGrab,
                TankCount, _tankAt, _tankTaken, out int grabbable, out int tank);

            // The action key never slaps (story 097): that has its own key.
            StartAnyGrab(monster, grabbable, tank, aim, slack);
        }

        /// <summary>
        /// The slap key (story 097): with the hand free and the cooldown run down, it slaps the opponent in reach
        /// nearest the aim, or with nobody in reach swings at the air; either way the cooldown starts again.
        /// </summary>
        void TrySlap(MonsterState monster, Vector2 aim)
        {
            if (monster.IsHolding || monster.IsHoldingTank || monster.IsHoldingWeapon || monster.SlapCooldown > 0f)
            {
                return;
            }

            MonsterState enemy = SlapCandidate(monster, aim);
            if (enemy != null && InSlapReach(monster, enemy))
            {
                Slap(monster, enemy);
                return;
            }

            monster.SlapCooldown = _config.SlapCooldownSeconds;
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.SlapMissed,
                Monster = (sbyte)monster.Slot,
                Other = -1,
                A = monster.Position
            });
        }

        /// <summary>
        /// Nothing else to pull up, but a tower in reach and the monster not raging (stories 081, 083, 089): the
        /// tower shudders, so the press is not lost without a sign.
        /// </summary>
        void RefuseTower(MonsterState monster, Vector2 aim, float slack)
        {
            int tower = GrabTargeting.Find(monster.Position, aim, _config.MonsterRadius + _config.GrabReach, slack, _layout, _config, _isStanding);
            if (tower < 0 || GrabTargeting.CanLift(Buildings[tower].Size, monster.IsRaging) || monster.IsAirborne)
            {
                return;
            }

            _events.Add(new SimEvent
            {
                Kind = SimEventKind.GrabRefused,
                Monster = (sbyte)monster.Slot,
                Other = -1,
                Building = (short)tower,
                Size = (byte)Buildings[tower].Size,
                A = Buildings[tower].Position
            });
        }

        void StartAnyGrab(MonsterState monster, int building, int tank, Vector2 aim, float slack)
        {
            if (tank >= 0)
            {
                StartTankGrab(monster, tank);
            }
            else if (building >= 0)
            {
                StartGrab(monster, building);
            }
            else
            {
                RefuseTower(monster, aim, slack);
            }
        }

        /// <summary>True when a monster holds or is pulling up this tank.</summary>
        public bool TankTaken(int tank)
        {
            foreach (MonsterState other in Monsters)
            {
                if (other.HeldTank == tank || other.GrabTank == tank)
                {
                    return true;
                }
            }

            return false;
        }

        Vector2 TankGround(int tank)
        {
            Vector3 at = _tanks[tank].Position;
            return new Vector2(at.x, at.z);
        }

        /// <summary>Starts pulling a tank up, as a building is pulled (story 074); not in the air.</summary>
        void StartTankGrab(MonsterState monster, int tank)
        {
            if (monster.IsAirborne)
            {
                return;
            }

            monster.Action = MonsterAction.Grabbing;
            monster.GrabTank = tank;
            monster.GrabTarget = MonsterState.NoBuilding;
            monster.GrabDuration = PullRules.TankSeconds(_config, monster.IsRaging);
            monster.ActionTimer = monster.GrabDuration;
        }

        /// <summary>The pull is done: the tank is in hand with a full load, if it is still there to take.</summary>
        void CompleteTankGrab(MonsterState monster)
        {
            int tank = monster.GrabTank;
            monster.Action = MonsterAction.Free;
            monster.GrabTank = MonsterState.NoTank;
            TankState state = tank < TankCount ? _tanks[tank] : default;
            if (tank >= TankCount || state.Hidden || state.Alert == TankTargeting.KnockedOut || TankTaken(tank))
            {
                _events.Add(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = (sbyte)monster.Slot, Building = MonsterState.NoBuilding });
                return;
            }

            monster.HeldTank = tank;
            monster.TankShots = _config.TankShots;
            monster.ShotCooldown = 0f;
            monster.HandSeconds = 0f;
            _events.Add(new SimEvent { Kind = SimEventKind.TankGrabbed, Monster = (sbyte)monster.Slot, Other = -1, Building = (short)tank, A = TankGround(tank) });
        }

        /// <summary>The tank in hand falls apart where the monster stands: its last shell, a drop or a hit.</summary>
        void BreakHeldTank(MonsterState monster)
        {
            int tank = monster.HeldTank;
            monster.HeldTank = MonsterState.NoTank;
            monster.TankShots = 0;
            monster.HandSeconds = 0f;
            _events.Add(new SimEvent { Kind = SimEventKind.TankBroken, Monster = (sbyte)monster.Slot, Other = -1, Building = (short)tank, A = monster.Position });
        }

        void StartGrab(MonsterState monster, int grabbable)
        {
            if (grabbable >= 0 && !monster.IsAirborne)
            {
                monster.Action = MonsterAction.Grabbing;
                monster.GrabTarget = grabbable;
                monster.GrabDuration = PullRules.BuildingSeconds(_config, Buildings[grabbable].Size, monster.IsRaging);
                monster.ActionTimer = monster.GrabDuration;
                _events.Add(new SimEvent
                {
                    Kind = SimEventKind.GrabStarted,
                    Monster = (sbyte)monster.Slot,
                    Building = (short)grabbable
                });
            }
        }

        void CancelGrab(MonsterState monster)
        {
            int target = monster.GrabTarget;
            monster.Action = MonsterAction.Free;
            monster.ActionTimer = 0f;
            monster.GrabTarget = MonsterState.NoBuilding;
            monster.GrabTank = MonsterState.NoTank;
            _events.Add(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = (sbyte)monster.Slot, Building = (short)target });
        }

        /// <summary>The building in hand breaks where the monster stands and starts to grow back in its slot.</summary>
        void DropHeld(MonsterState monster)
        {
            BuildingState dropped = Buildings[monster.HeldBuilding];
            monster.HeldBuilding = MonsterState.NoBuilding;
            StartRegrow(dropped);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.BuildingBroken,
                Monster = (sbyte)monster.Slot,
                Building = (short)dropped.Index,
                Size = (byte)dropped.Size,
                A = monster.Position
            });
        }

        void CompleteGrab(MonsterState monster)
        {
            if (monster.GrabTank != MonsterState.NoTank)
            {
                CompleteTankGrab(monster);
                return;
            }

            monster.Action = MonsterAction.Free;
            int target = monster.GrabTarget;
            monster.GrabTarget = MonsterState.NoBuilding;
            if (target == MonsterState.NoBuilding || Buildings[target].Phase != BuildingPhase.Standing)
            {
                _events.Add(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = (sbyte)monster.Slot, Building = (short)target });
                return;
            }

            Buildings[target].Phase = BuildingPhase.Held;
            monster.HeldBuilding = target;
            _events.Add(new SimEvent { Kind = SimEventKind.Grabbed, Monster = (sbyte)monster.Slot, Building = (short)target });
        }

        void Slap(MonsterState monster, MonsterState enemy)
        {
            monster.SlapCooldown = _config.SlapCooldownSeconds;
            Vector2 delta = enemy.Position - monster.Position;
            Vector2 away = delta.sqrMagnitude > 0.0001f ? delta.normalized : monster.Facing;
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.Slapped,
                Monster = (sbyte)monster.Slot,
                Other = (sbyte)enemy.Slot,
                A = enemy.Position
            });
            ApplyHit(enemy, monster.Slot, _config.SlapDamage * RageFactor(monster.Slot), away * _config.SlapKnockbackSpeed, _config.SlapStunSeconds, HitKind.Slap);
        }
    }
}
