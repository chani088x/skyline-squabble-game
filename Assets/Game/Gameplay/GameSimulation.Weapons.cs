using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// The rules of what is fired or swung from the hand: a tank's shells (story 074), the hammer and the water gun (story
    /// 076; its stream straight along the crosshair, story 112), and how long they last (story 099).
    /// </summary>
    public sealed partial class GameSimulation
    {
        /// <summary>
        /// Fires a shell from the tank in hand toward the aim point, within the tank's range (story 074). One
        /// every interval; the last one leaves the tank in pieces.
        /// </summary>
        void FireTankShot(MonsterState monster, Vector2 aim)
        {
            if (monster.ShotCooldown > 0f || monster.TankShots <= 0)
            {
                return;
            }

            Fire(monster, aim, _config.ShellShot, monster.HeldTank);
            monster.TankShots--;
            monster.ShotCooldown = _config.TankShotIntervalSeconds;
            if (monster.TankShots == 0)
            {
                BreakHeldTank(monster);
            }
        }

        /// <summary>
        /// Starts a shot of this kind from the monster toward the aim point, within its range, and announces it: a
        /// shell with the tank it came from, a water shot with the gun.
        /// </summary>
        void Fire(MonsterState monster, Vector2 aim, in ShotSpec spec, int tank)
        {
            Launch(monster, PlanShot(monster, aim, in spec), spec.Water, tank);
        }

        /// <summary>Starts a shot along this path and announces it.</summary>
        void Launch(MonsterState monster, in FlightPath path, bool water, int tank)
        {
            var shot = new ShotState
            {
                Id = _nextShotId++,
                Shooter = monster.Slot,
                Tank = tank,
                Water = water,
                Origin = path.Origin,
                Target = path.Target,
                OriginHeight = path.OriginHeight,
                EndHeight = path.EndHeight,
                ArcHeight = path.ArcHeight,
                Duration = path.Duration,
                Blocker = path.Blocker
            };
            _shots.Add(shot);
            _events.Add(new SimEvent
            {
                Kind = water ? SimEventKind.WaterFired : SimEventKind.ShotFired,
                Monster = (sbyte)monster.Slot,
                Other = -1,
                Building = (short)(water ? 0 : tank),
                Size = water ? (byte)GroundItemKind.WaterGun : (byte)0,
                ThrowId = shot.Id,
                A = shot.Origin,
                B = shot.Target,
                Value = shot.Duration,
                Value2 = shot.OriginHeight,
                Value3 = shot.ArcHeight,
                Value4 = shot.EndHeight
            });
        }

        /// <summary>
        /// The path a shot of this kind from this monster toward the aim takes: within its range, cut short at the
        /// first standing building in its way (story 101). The computer opponent asks it before it fires.
        /// </summary>
        public FlightPath PlanShot(MonsterState monster, Vector2 aim, in ShotSpec spec)
        {
            Vector2 target = ClampAim(monster.Position, aim, spec.Range);
            FlightPath open = FlightPath.Open(monster.Position, target, spec.MuzzleHeight + monster.Height, 0f, spec.ArcHeight, spec.FlightSeconds((target - monster.Position).magnitude));
            return StopAtBuildings(in open, _config.ShotBlockPadding);
        }

        /// <summary>
        /// The path of a water stream (story 112): straight from the gun toward the aim point at
        /// <paramref name="aimHeight"/>, for at most <see cref="GameConfig.WaterRange"/> and within the arena. It ends on
        /// the ground, at the first standing building in its way (story 101), or in the air at its range; the bodies on
        /// its way are looked for as it flies. The computer opponent asks it before it fires.
        /// </summary>
        public FlightPath PlanWater(MonsterState monster, Vector2 aim, float aimHeight)
        {
            return ShotRules.PlanWater(_config, _layout, _isStanding, monster.Position, monster.Height, monster.Facing, aim, aimHeight);
        }

        /// <summary>
        /// A shell ran into this building (story 101): it breaks if it is standing and no bigger than
        /// <see cref="GameConfig.ShellBreakMaxSize"/>; a tower never does. The defence force's shells call it on the host.
        /// </summary>
        /// <returns>True when the building broke.</returns>
        public bool BreakByShell(int building)
        {
            if (building < 0 || building >= Buildings.Length)
            {
                return false;
            }

            BuildingState wall = Buildings[building];
            if (wall.Phase != BuildingPhase.Standing || wall.Size == BuildingSize.Huge || wall.Size > _config.ShellBreakMaxSize)
            {
                return false;
            }

            BreakBuilding(wall);
            return true;
        }

        void StepShots(float deltaTime)
        {
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                ShotState shot = _shots[i];
                float before = shot.Progress;
                shot.Elapsed += deltaTime;

                // A water stream splashes on the first body it meets on the way it flew this step (story 112).
                if (shot.Water && StreamMeetsBody(shot, before, shot.Progress, out MonsterState struck, out Vector3 at))
                {
                    _shots.RemoveAt(i);
                    SplashOn(shot, struck, at);
                    continue;
                }

                if (shot.Progress >= 1f)
                {
                    _shots.RemoveAt(i);
                    LandShot(shot);
                }
            }
        }

        /// <summary>
        /// The first other standing monster whose body the stream passes through between two points of its flight, and
        /// where: a body is <see cref="GameConfig.WaterBodyHeight"/> tall from its feet and as wide as the monster
        /// with the stream's thickness (<see cref="GameConfig.WaterStreamRadius"/>).
        /// </summary>
        bool StreamMeetsBody(ShotState shot, float from, float to, out MonsterState struck, out Vector3 at)
        {
            Vector3 start = shot.At(from);
            Vector3 end = shot.At(to);
            struck = null;
            float first = float.MaxValue;
            float radius = _config.MonsterRadius + _config.WaterStreamRadius;
            foreach (MonsterState other in Monsters)
            {
                if (other.Slot == shot.Shooter || IsDown(other)
                    || !StreamBodies.Enters(start, end, other.Position, radius, other.Height, other.Height + _config.WaterBodyHeight, out float t)
                    || t >= first)
                {
                    continue;
                }

                first = t;
                struck = other;
            }

            at = struck != null ? Vector3.Lerp(start, end, first) : Vector3.zero;
            return struck != null;
        }

        /// <summary>A stream splashes on a body (story 112): that monster alone is hurt and pushed on along the stream.</summary>
        void SplashOn(ShotState shot, MonsterState struck, Vector3 at)
        {
            ShotSpec spec = _config.WaterShot;
            float damage = spec.Damage * RageFactor(shot.Shooter);
            Vector2 flight = shot.Target - shot.Origin;
            Vector2 toward = struck.Position - shot.Origin;
            Vector2 push = flight.sqrMagnitude > 0.0001f ? flight.normalized : toward.sqrMagnitude > 0.0001f ? toward.normalized : Vector2.up;
            ApplyHit(struck, shot.Shooter, damage, push * spec.KnockbackSpeed, spec.StunSeconds, spec.Hit);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.WaterLanded,
                Monster = (sbyte)shot.Shooter,
                Other = (sbyte)struck.Slot,
                Size = (byte)GroundItemKind.WaterGun,
                ThrowId = shot.Id,
                A = new Vector2(at.x, at.z),
                Value = damage,
                Value2 = at.y
            });
        }

        /// <summary>
        /// A shot lands: every other monster near enough is hurt, stunned for the shot's time and pushed away (a
        /// shell hard, a water shot a little). The reach is measured to the edge of a body: a shot aimed at a
        /// monster lands on the near side of it, where the crosshair meets its body, a body's width from its middle.
        /// One that ran into a building lands there, measured from the foot of the wall (story 101); a shell breaks
        /// that building if it is small, a water shot leaves it.
        /// </summary>
        void LandShot(ShotState shot)
        {
            ShotSpec spec = shot.Water ? _config.WaterShot : _config.ShellShot;
            float damage = spec.Damage * RageFactor(shot.Shooter);
            int victim = -1;

            // A stream that reached its range in the air is spent there and wets nobody (story 112).
            bool spent = shot.Water && shot.Blocker < 0 && shot.EndHeight > SpentHeight;
            foreach (MonsterState other in Monsters)
            {
                if (spent)
                {
                    break;
                }

                if (other.Slot == shot.Shooter || IsDown(other))
                {
                    continue;
                }

                Vector2 away = other.Position - shot.Target;
                if (away.magnitude > spec.HitRadius + _config.MonsterRadius || other.Height >= _config.BlastDodgeHeight)
                {
                    continue;
                }

                // Landing right on a body's middle, a shell pushes it a fixed way and a water shot on along its flight.
                Vector2 straightOn = shot.Water ? (shot.Target - shot.Origin).normalized : Vector2.up;
                Vector2 push = away.sqrMagnitude > 0.0001f ? away.normalized : straightOn;
                ApplyHit(other, shot.Shooter, damage, push * spec.KnockbackSpeed, spec.StunSeconds, spec.Hit);
                if (victim < 0)
                {
                    victim = other.Slot;
                }
            }

            if (!shot.Water && shot.Blocker >= 0)
            {
                BreakByShell(shot.Blocker);
            }

            _events.Add(new SimEvent
            {
                Kind = shot.Water ? SimEventKind.WaterLanded : SimEventKind.ShotLanded,
                Monster = (sbyte)shot.Shooter,
                Other = (sbyte)victim,
                Building = (short)(shot.Water ? 0 : shot.Tank),
                Size = shot.Water ? (byte)GroundItemKind.WaterGun : (byte)0,
                ThrowId = shot.Id,
                A = shot.Target,
                Value = victim >= 0 ? damage : 0f,
                Value2 = shot.EndHeight,
                Value3 = spent ? 1f : 0f
            });
        }

        /// <summary>A stream that ends higher than this off the ground, with no building in its way, ends in the air.</summary>
        const float SpentHeight = 0.05f;

        /// <summary>The weapon in hand is used where the crosshair points (story 076).</summary>
        void UseWeapon(MonsterState monster, Vector2 aim, float aimHeight)
        {
            if (monster.Weapon == (int)GroundItemKind.Hammer)
            {
                SwingHammer(monster, aim);
            }
            else
            {
                FireWater(monster, aim, aimHeight);
            }
        }

        /// <summary>
        /// A swing of the hammer: it hits the monster within its reach that the aim is nearest to, harder and
        /// from farther than a slap, but none with a standing building in between (story 101). Every swing wears it,
        /// hit or miss; the last breaks it.
        /// </summary>
        void SwingHammer(MonsterState monster, Vector2 aim)
        {
            if (monster.SlapCooldown > 0f)
            {
                return;
            }

            monster.SlapCooldown = _config.HammerCooldownSeconds;
            monster.WeaponUses--;
            MonsterState struck = null;
            float best = float.MaxValue;
            foreach (MonsterState other in Monsters)
            {
                if (other == monster || IsDown(other)
                    || (other.Position - monster.Position).magnitude > _config.HammerRange
                    || Mathf.Abs(other.Height - monster.Height) > _config.HammerReachHeight
                    || StrikeBlocked(monster, other))
                {
                    continue;
                }

                float score = (other.Position - aim).sqrMagnitude;
                if (score < best)
                {
                    best = score;
                    struck = other;
                }
            }

            _events.Add(new SimEvent
            {
                Kind = SimEventKind.WeaponSwung,
                Monster = (sbyte)monster.Slot,
                Other = (sbyte)(struck != null ? struck.Slot : -1),
                Size = (byte)GroundItemKind.Hammer,
                A = struck != null ? struck.Position : ClampAim(monster.Position, aim, _config.HammerRange),
                Value = struck != null ? _config.HammerDamage * RageFactor(monster.Slot) : 0f
            });

            if (struck != null)
            {
                Vector2 delta = struck.Position - monster.Position;
                Vector2 away = delta.sqrMagnitude > 0.0001f ? delta.normalized : monster.Facing;
                ApplyHit(struck, monster.Slot, _config.HammerDamage * RageFactor(monster.Slot), away * _config.HammerKnockbackSpeed, _config.HammerStunSeconds, HitKind.Hammer);
            }

            if (monster.WeaponUses <= 0)
            {
                BreakWeapon(monster);
            }
        }

        /// <summary>
        /// A water shot flies straight along the crosshair to the point it rests on and on (story 112,
        /// <see cref="PlanWater"/>); the last one breaks the gun.
        /// </summary>
        void FireWater(MonsterState monster, Vector2 aim, float aimHeight)
        {
            if (monster.ShotCooldown > 0f)
            {
                return;
            }

            Launch(monster, PlanWater(monster, aim, aimHeight), true, MonsterState.NoTank);
            monster.WeaponUses--;
            monster.ShotCooldown = _config.WaterIntervalSeconds;
            if (monster.WeaponUses <= 0)
            {
                BreakWeapon(monster);
            }
        }

        /// <summary>
        /// The weapon or the tank in hand runs out of time (story 099): held <see cref="GameConfig.HandItemSeconds"/>, it
        /// is gone as if its last swing or shell were spent. A hand without either keeps no time.
        /// </summary>
        void StepHandTime(MonsterState monster, float deltaTime)
        {
            if (!monster.IsHoldingWeapon && !monster.IsHoldingTank)
            {
                monster.HandSeconds = 0f;
                return;
            }

            monster.HandSeconds += deltaTime;
            if (monster.HandSeconds < _config.HandItemSeconds)
            {
                return;
            }

            if (monster.IsHoldingTank)
            {
                BreakHeldTank(monster);
            }
            else
            {
                BreakWeapon(monster);
            }
        }

        /// <summary>The weapon in hand is gone: worn out, thrown away or out of time.</summary>
        void BreakWeapon(MonsterState monster)
        {
            int kind = monster.Weapon;
            monster.Weapon = MonsterState.NoItem;
            monster.WeaponUses = 0;
            monster.HandSeconds = 0f;
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.WeaponBroken,
                Monster = (sbyte)monster.Slot,
                Other = -1,
                Size = (byte)kind,
                A = monster.Position
            });
        }
    }
}
