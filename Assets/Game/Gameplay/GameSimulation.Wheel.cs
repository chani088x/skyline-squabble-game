using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of the Ferris wheel (story 078).</summary>
    public sealed partial class GameSimulation
    {
        void ResetWheel()
        {
            WheelState wheel = Wheel;
            bool city = _config.UseCityLayout;
            wheel.Home = WheelState.HomeOf(_config);
            wheel.HomePlane = WheelState.PlaneOf(_config);
            wheel.Phase = _config.FerrisWheel && (!city || _config.MapHasFerrisWheel) ? WheelPhase.OnStand : WheelPhase.Gone;
            wheel.Position = wheel.Home;
            wheel.Heading = wheel.HomePlane;
            wheel.Rider = -1;
            wheel.LastRider = -1;
            wheel.Seconds = 0f;
            wheel.Rolled = 0f;
            MakeWheelWhole();
        }

        /// <summary>The wheel as it stands on its stand and as a ride begins (story 122): whole, having hit nothing.</summary>
        void MakeWheelWhole()
        {
            WheelState wheel = Wheel;
            wheel.Broken = 0;
            wheel.Durability = _config.WheelDurability;
            wheel.WornOutBy = WheelState.BrokenByBuildings;
            if (wheel.Rehit.Length != Monsters.Length)
            {
                wheel.Rehit = new float[Monsters.Length];
            }
            else
            {
                System.Array.Clear(wheel.Rehit, 0, wheel.Rehit.Length);
            }
        }

        /// <summary>
        /// With a ticket (stories 087, 089, design/feature-plan-2026-12.md S11g), a monster pressing its board key
        /// (F) beside the wheel on its stand gets on: the wheel leaves its stand and rolls along its plane, toward
        /// the middle of the land whichever way the monster faced (story 122), steered by the rider. The ticket is
        /// used up by the ride. (It took the jump boost until story 083, then a double jump to the stand's height.)
        /// </summary>
        void TryBoardWheel(MonsterState monster)
        {
            WheelState wheel = Wheel;
            if (wheel.Phase != WheelPhase.OnStand || !monster.HasWheelTicket || IsDown(monster)
                || !WheelState.InBoardingReach(monster.Position, wheel.Home, wheel.HomePlane, _config))
            {
                return;
            }

            monster.HasWheelTicket = false;

            wheel.Phase = WheelPhase.Ridden;
            wheel.Rider = monster.Slot;
            wheel.LastRider = monster.Slot;
            wheel.Position = wheel.Home;
            wheel.Heading = WheelState.DepartureOf(wheel.Home, wheel.HomePlane, monster.Facing, _config.ArenaHalfSize);
            wheel.Rolled = 0f;
            MakeWheelWhole();
            monster.RidingWheel = true;
            monster.Action = MonsterAction.Free;
            monster.Velocity = Vector2.zero;
            monster.Knockback = Vector2.zero;
            monster.DashTimer = 0f;
            monster.Position = wheel.Position;
            monster.Height = _config.WheelRideHeight;
            monster.VerticalSpeed = 0f;
            _events.Add(new SimEvent { Kind = SimEventKind.WheelBoarded, Monster = (sbyte)monster.Slot, Other = -1, A = wheel.Position });
        }

        /// <summary>The rider turns the wheel towards the move input at its rate; a jump gets off.</summary>
        void SteerWheel(MonsterState monster, in MonsterInput input, float deltaTime)
        {
            WheelState wheel = Wheel;
            if (input.Jump)
            {
                LeaveWheel(monster);
                return;
            }

            // Steered like a car (the user, 2026-12-01): only the move's part across the wheel turns it, left
            // or right, as hard as the stick is pushed; the wheel always rolls forward at its own speed.
            float steer = WheelState.SteerOf(input.Move, wheel.Heading);
            if (Mathf.Abs(steer) > 0.01f)
            {
                float from = Mathf.Atan2(wheel.Heading.y, wheel.Heading.x) * Mathf.Rad2Deg;
                float angle = (from - (steer * _config.WheelTurnDegreesPerSecond * deltaTime)) * Mathf.Deg2Rad;
                wheel.Heading = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }

            Vector2 toAim = input.Aim - monster.Position;
            if (toAim.sqrMagnitude > 0.01f)
            {
                monster.Facing = toAim.normalized;
            }
        }

        /// <summary>
        /// A blow on the wheel's rider (story 122): it hurts as ever but neither pushes nor stuns, and the rider
        /// stays on; the wheel takes the blow's damage times its factor. Worn out by that it breaks and the rider
        /// falls. A rider the blow knocks out comes off, and the wheel rolls on alone.
        /// </summary>
        void HitWheelRider(MonsterState rider, int attacker, float damage, HitKind kind)
        {
            rider.Health = Mathf.Max(0f, rider.Health - damage);
            AddHitEvent(rider, attacker, damage, kind);
            WearWheel(damage * _config.WheelRiderHitWearFactor, WheelState.BrokenByABlow);
            if (Wheel.Durability <= 0f)
            {
                EndWheel(SimEventKind.WheelBroken, Wheel.WornOutBy);
            }
            else if (IsDown(rider))
            {
                LeaveWheel(rider);
            }
        }

        /// <summary>Takes this much off what the wheel can still take (story 122); the wear that uses it up is what broke it.</summary>
        void WearWheel(float amount, float cause)
        {
            WheelState wheel = Wheel;
            if (wheel.Durability <= 0f || amount <= 0f)
            {
                return;
            }

            wheel.Durability = Mathf.Max(0f, wheel.Durability - amount);
            if (wheel.Durability <= 0f)
            {
                wheel.WornOutBy = cause;
            }
        }

        /// <summary>The rider gets off (or falls as the wheel breaks) and drops; the wheel rolls on alone.</summary>
        void LeaveWheel(MonsterState monster)
        {
            monster.RidingWheel = false;
            monster.VerticalSpeed = 0f;
            monster.JumpCut = true;
            monster.AirJumpsUsed = _config.MaxAirJumps;
            WheelState wheel = Wheel;
            if (wheel.Rider == monster.Slot)
            {
                wheel.Rider = -1;
                if (wheel.Phase == WheelPhase.Ridden)
                {
                    wheel.Phase = WheelPhase.Rolling;
                    wheel.Seconds = _config.WheelRollSeconds;
                }
            }

            _events.Add(new SimEvent { Kind = SimEventKind.WheelLeft, Monster = (sbyte)monster.Slot, Other = -1, A = wheel.Position });
        }

        /// <summary>
        /// A loose wheel rolls on at its speed, flattening the buildings and hurting the monsters it touches, each
        /// of which wears it (story 122), until it is worn out, its time alone runs out or it rolls into the sea;
        /// then it waits to stand again.
        /// </summary>
        void StepWheel(float deltaTime)
        {
            WheelState wheel = Wheel;
            if (wheel.Phase == WheelPhase.Gone)
            {
                if (_config.FerrisWheel && wheel.Seconds > 0f)
                {
                    wheel.Seconds -= deltaTime;
                    if (wheel.Seconds <= 0f)
                    {
                        ResetWheel();
                        _events.Add(new SimEvent { Kind = SimEventKind.WheelRestored, Other = -1, A = wheel.Position });
                    }
                }

                return;
            }

            if (!wheel.IsLoose)
            {
                return;
            }

            for (int slot = 0; slot < wheel.Rehit.Length; slot++)
            {
                wheel.Rehit[slot] = Mathf.Max(0f, wheel.Rehit[slot] - deltaTime);
            }

            float distance = _config.MoveSpeed * _config.WheelSpeedFactor * deltaTime;
            wheel.Position += wheel.Heading * distance;
            wheel.Rolled += distance;
            if (wheel.Rider >= 0)
            {
                MonsterState rider = Monsters[wheel.Rider];
                rider.Position = wheel.Position;
                rider.Height = _config.WheelRideHeight;
                rider.VerticalSpeed = 0f;
            }

            float limit = _config.ArenaHalfSize;
            if (Mathf.Abs(wheel.Position.x) > limit || Mathf.Abs(wheel.Position.y) > limit)
            {
                EndWheel(SimEventKind.WheelSunk, 0f);
                return;
            }

            var across = new Vector2(-wheel.Heading.y, wheel.Heading.x);
            float reach = _config.WheelRadius * _config.WheelReachFactor;
            foreach (BuildingState building in Buildings)
            {
                if (building.Phase != BuildingPhase.Standing || wheel.Durability <= 0f)
                {
                    continue;
                }

                float half = _config.SpecOf(building.Size).FootprintHalfSize;
                Vector2 offset = building.Position - wheel.Position;
                if (Mathf.Abs(Vector2.Dot(offset, wheel.Heading)) <= reach + half && Mathf.Abs(Vector2.Dot(offset, across)) <= _config.WheelHalfThickness + half)
                {
                    BreakBuilding(building);
                    wheel.Broken++;
                    WearWheel(_config.WheelBuildingWear, WheelState.BrokenByBuildings);
                }
            }

            foreach (MonsterState other in Monsters)
            {
                // Never the monster that rode it: getting off, it drops where the wheel is. Nor one it hit a moment
                // ago (story 122): it rolls on after a hit, and would otherwise hit the one it pushes along every step.
                if (wheel.Durability <= 0f || wheel.Rehit[other.Slot] > 0f || other.RidingWheel || other.Slot == wheel.LastRider || IsDown(other)
                    || other.Height >= _config.WheelRideHeight * 0.5f)
                {
                    continue;
                }

                Vector2 offset = other.Position - wheel.Position;
                float sideways = Vector2.Dot(offset, across);
                if (Mathf.Abs(Vector2.Dot(offset, wheel.Heading)) <= reach + _config.MonsterRadius && Mathf.Abs(sideways) <= _config.WheelHalfThickness + _config.MonsterRadius)
                {
                    Vector2 push = (wheel.Heading + (across * Mathf.Sign(sideways == 0f ? 1f : sideways))).normalized;
                    wheel.Rehit[other.Slot] = _config.WheelRehitSeconds;
                    ApplyHit(other, wheel.LastRider, _config.WheelMonsterDamage, push * _config.WheelKnockbackSpeed, _config.WheelStunSeconds, HitKind.Wheel);
                    WearWheel(_config.WheelMonsterWear, WheelState.BrokenByAMonster);
                }
            }

            if (wheel.Durability <= 0f)
            {
                EndWheel(SimEventKind.WheelBroken, wheel.WornOutBy);
            }
            else if (wheel.Phase == WheelPhase.Rolling)
            {
                wheel.Seconds -= deltaTime;
                if (wheel.Seconds <= 0f)
                {
                    EndWheel(SimEventKind.WheelBroken, WheelState.BrokenByTime);
                }
            }
        }

        /// <summary>The wheel breaks or sinks: its rider falls, and it waits to stand on its stand again.</summary>
        void EndWheel(SimEventKind kind, float why)
        {
            WheelState wheel = Wheel;
            if (wheel.Rider >= 0)
            {
                LeaveWheel(Monsters[wheel.Rider]);
            }

            wheel.Phase = WheelPhase.Gone;
            wheel.Seconds = _config.WheelRespawnSeconds;
            _events.Add(new SimEvent { Kind = kind, Monster = (sbyte)wheel.LastRider, Other = -1, A = wheel.Position, Value = why });
        }
    }
}
