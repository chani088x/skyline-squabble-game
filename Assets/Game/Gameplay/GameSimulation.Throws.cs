using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// The rules of thrown buildings: the throw, its flight under the one gravity (story 100) and where it lands, on
    /// the ground or against the first standing building in its way (story 101).
    /// </summary>
    public sealed partial class GameSimulation
    {
        /// <summary>
        /// The path a building of this size thrown by this monster toward the aim takes: within its range, under the
        /// one gravity (story 100), and cut short at the first standing building in its way (story 101). The computer
        /// opponent asks it before it throws.
        /// </summary>
        public FlightPath PlanThrow(MonsterState monster, BuildingSize size, Vector2 aim)
        {
            return ShotRules.PlanThrow(_config, _layout, _isStanding, monster.Position, monster.Height, size, aim);
        }

        /// <summary>
        /// A flight as it really goes (story 101): cut short where it first runs into a standing building, each made
        /// <paramref name="padding"/> larger for the size of what flies. The defence force's shells go this way too.
        /// </summary>
        public FlightPath StopAtBuildings(in FlightPath path, float padding)
        {
            return FlightBlocking.Stop(in path, padding, _layout, _config, _isStanding);
        }

        void StartThrow(MonsterState monster, Vector2 aim)
        {
            BuildingState building = Buildings[monster.HeldBuilding];
            FlightPath path = PlanThrow(monster, building.Size, aim);
            var flight = new ThrowState
            {
                Id = _nextThrowId++,
                Thrower = monster.Slot,
                Building = building.Index,
                Size = building.Size,
                Origin = path.Origin,
                Target = path.Target,
                OriginHeight = path.OriginHeight,
                EndHeight = path.EndHeight,
                ArcHeight = path.ArcHeight,
                Duration = path.Duration,
                Blocker = path.Blocker
            };
            _throws.Add(flight);

            building.Phase = BuildingPhase.Flying;
            monster.HeldBuilding = MonsterState.NoBuilding;
            monster.Action = MonsterAction.Recovering;
            monster.ActionTimer = _config.ThrowRecoverySeconds;
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.ThrowStarted,
                Monster = (sbyte)monster.Slot,
                Building = (short)building.Index,
                ThrowId = flight.Id,
                Size = (byte)flight.Size,
                A = flight.Origin,
                B = flight.Target,
                Value = flight.Duration,
                Value2 = flight.OriginHeight,
                Value3 = flight.ArcHeight,
                Value4 = flight.EndHeight
            });
        }

        /// <summary>Limits an aim point to a throw's range and the arena.</summary>
        public Vector2 ClampAim(Vector2 from, Vector2 aim, float maxRange)
        {
            return ThrowArc.ClampAim(_config, from, aim, maxRange);
        }

        void StepThrows(float deltaTime)
        {
            for (int i = _throws.Count - 1; i >= 0; i--)
            {
                ThrowState flight = _throws[i];
                flight.Elapsed += deltaTime;
                Vector3 position = flight.At(flight.Progress);
                Vector2 ground = new Vector2(position.x, position.z);

                // A building low enough on its way down lands on whichever other monster it meets first.
                MonsterState struck = null;
                if (flight.Progress >= _config.DirectHitMinProgress && position.y <= _config.DirectHitMaxHeight)
                {
                    float nearest = _config.DirectHitRadius + _config.MonsterRadius;
                    foreach (MonsterState other in Monsters)
                    {
                        float distance = (ground - other.Position).magnitude;
                        if (other.Slot != flight.Thrower && !IsDown(other) && distance <= nearest)
                        {
                            nearest = distance;
                            struck = other;
                        }
                    }
                }

                if (struck != null || flight.Progress >= 1f)
                {
                    _throws.RemoveAt(i);
                    if (struck != null)
                    {
                        Land(flight, ground, 0f, struck);
                    }
                    else
                    {
                        Land(flight, flight.Target, flight.EndHeight, null);
                    }
                }
            }
        }

        /// <param name="point">Where it lands, on the ground plane; the blast spreads along the ground from there.</param>
        /// <param name="height">How high it lands: 0 on the ground, up a wall or on a roof when a building was in its way.</param>
        /// <param name="struck">The monster the building came down on, or null when it reached the ground or a building.</param>
        void Land(ThrowState flight, Vector2 point, float height, MonsterState struck)
        {
            BuildingSpec spec = _config.SpecOf(flight.Size);
            int victim = -1;
            float damage = 0f;

            // Every other monster in the blast is hurt; the event names the one hurt most. A building never hurts its
            // thrower (story 098 had it do so after a moment; taken out 2026-12-05, see story 100).
            foreach (MonsterState other in Monsters)
            {
                if (other.Slot == flight.Thrower || IsDown(other))
                {
                    continue;
                }

                bool directHit = other == struck;
                float distance = (other.Position - point).magnitude;

                // The blast runs along the ground: a monster high enough in the air is only hurt by a direct hit.
                if (!directHit && (distance > spec.BlastRadius || other.Height >= _config.BlastDodgeHeight))
                {
                    continue;
                }

                float falloff = directHit ? 1f : Mathf.Lerp(1f, _config.BlastEdgeDamageFactor, Mathf.Clamp01(distance / spec.BlastRadius));
                float dealt = spec.Damage * falloff * RageFactor(flight.Thrower);
                if (dealt > damage)
                {
                    damage = dealt;
                    victim = other.Slot;
                }

                Vector2 away = distance > 0.01f ? (other.Position - point) / distance : other.Facing * -1f;
                ApplyHit(other, flight.Thrower, dealt, away * _config.BlastKnockbackSpeed, _config.HitStunSeconds, HitKind.Building);
            }

            BuildingState thrown = Buildings[flight.Building];
            StartRegrow(thrown);

            // A tower stands through any blast (story 081): only a pull or the rolling Ferris wheel brings it down.
            float breakRadius = spec.BlastRadius * _config.BlastBuildingRadiusFactor;
            foreach (BuildingState building in Buildings)
            {
                if (building.Phase == BuildingPhase.Standing && building.Size != BuildingSize.Huge
                    && (building.Position - point).magnitude <= breakRadius + _config.SpecOf(building.Size).FootprintHalfSize)
                {
                    BreakBuilding(building);
                }
            }

            // The building it ran into breaks too, a tower excepted (story 101), wherever on its wall or roof it was hit.
            if (struck == null && flight.Blocker >= 0 && flight.Blocker < Buildings.Length)
            {
                BuildingState wall = Buildings[flight.Blocker];
                if (wall.Phase == BuildingPhase.Standing && wall.Size != BuildingSize.Huge)
                {
                    BreakBuilding(wall);
                }
            }

            _events.Add(new SimEvent
            {
                Kind = SimEventKind.ThrowLanded,
                Monster = (sbyte)flight.Thrower,
                Other = (sbyte)victim,
                Building = (short)flight.Building,
                ThrowId = flight.Id,
                Size = (byte)flight.Size,
                A = point,
                Value = damage,
                Value2 = height
            });
        }
    }
}
