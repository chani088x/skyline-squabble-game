using System;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.AI
{
    /// <summary>
    /// Single-player opponent (design/game-brief.md MVP feature 4). It fills the same
    /// <see cref="MonsterInput"/> a human does, so it can only do what a player can. Buildings are
    /// chosen by utility score; all numbers come from <see cref="AiProfile"/>.
    /// </summary>
    public sealed class AiBrain
    {
        /// <summary>Observable decision state, for logs and debug drawing.</summary>
        public enum Goal
        {
            Idle,
            Dodge,
            Gather,
            Approach,
            Aim,
            Brawl,

            /// <summary>Getting out of the water's way (story 084).</summary>
            Flee,

            /// <summary>Going for the Ferris wheel in the finale, or riding it (story 084).</summary>
            Wheel
        }

        const float CloseEnough = 0.1f;

        readonly AiProfile _profile;
        readonly int _slot;
        readonly System.Random _random;

        int _targetBuilding = -1;

        /// <summary>True while it heads back into the dry circle (story 084), until it is well inside.</summary>
        bool _fleeing;
        float _retargetTimer;
        float _aimTimer;
        Vector2 _aimError;
        ushort _reactingTo;
        float _reactionTimer;
        bool _noticedThreat;
        bool _wantsDodgeDash;
        bool _wantsDodgeJump;
        float _sidestepTimer;
        Vector2 _sidestep;
        float _stuckTimer;
        Vector2 _stuckAnchor;
        bool _standingStill;

        /// <summary>How long its opponent has been in front of where it faces (story 121): it slaps only one it has turned to.</summary>
        float _facedFoeSeconds;

        /// <summary>The tuning this opponent plays with.</summary>
        public AiProfile Profile => _profile;

        public AiBrain(AiProfile profile, int slot, int seed)
        {
            _profile = profile;
            _slot = slot;
            _random = new System.Random(seed);
            _aimError = RollAimError();
        }

        /// <summary>Current decision.</summary>
        public Goal CurrentGoal { get; private set; } = Goal.Idle;

        /// <summary>When true the AI stands still. Used to exercise the win path.</summary>
        public bool Passive { get; set; }

        /// <summary>Produces this tick's intent.</summary>
        public MonsterInput Decide(GameSimulation simulation, float deltaTime)
        {
            MonsterState me = simulation.Monsters[_slot];

            // With more than one other, the nearest standing one is the opponent.
            int foeSlot = simulation.NearestFoe(_slot, me.Position);
            if (foeSlot < 0)
            {
                return new MonsterInput { Aim = me.Position + me.Facing, JumpHeld = true, ActionHeld = true };
            }

            MonsterState foe = simulation.Monsters[foeSlot];
            _facedFoeSeconds = simulation.FacesForASlap(me, foe) ? _facedFoeSeconds + deltaTime : 0f;

            // The AI always jumps to full height, and keeps the button down so a tower it pulls comes up (story 084).
            var input = new MonsterInput { Aim = foe.Position, JumpHeld = true, ActionHeld = true };
            if (Passive || simulation.Phase != MatchPhase.Fighting)
            {
                SetGoal(Goal.Idle);
                return input;
            }

            _standingStill = false;
            if (me.RidingWheel)
            {
                // On the wheel it steers at the opponent (story 084); a jump would only get it off.
                SetGoal(Goal.Wheel);
                input.Move = (foe.Position - me.Position).normalized;
                return input;
            }

            if (TryDodge(simulation, me, deltaTime, ref input))
            {
                UpdateStuck(me, input.Move, deltaTime);
                return input;
            }

            if (me.Action != MonsterAction.Free)
            {
                _stuckTimer = 0f;
                _stuckAnchor = me.Position;
                return input;
            }

            if (TryFleeSea(simulation, me, ref input) || TryRideWheel(simulation, me, ref input))
            {
                UpdateStuck(me, input.Move, deltaTime);
                return input;
            }

            if (me.IsHoldingWeapon)
            {
                UseWeapon(simulation, me, foe, ref input);
            }
            else if (me.IsHoldingTank)
            {
                Shoot(simulation, me, foe, ref input);
            }
            else if (me.IsHolding)
            {
                Attack(simulation, me, foe, deltaTime, ref input);
            }
            else if (!TryBrawl(simulation, me, foe, ref input) && !TryEat(simulation, me, foe, ref input)
                && !TrySeekTicket(simulation, me, ref input)
                && !TrySeekSnack(simulation, me, ref input) && !TrySeekWeapon(simulation, me, ref input)
                && !TrySeekTank(simulation, me, ref input))
            {
                Gather(simulation, me, foe, deltaTime, ref input);
            }

            UpdateStuck(me, input.Move, deltaTime);
            if (_sidestepTimer > 0f)
            {
                input.Move = _sidestep;
            }

            KeepInside(simulation, me, ref input);
            return input;
        }

        /// <summary>
        /// The circle the AI keeps to while the sea comes (story 084): where the water stops next while that is
        /// shown, otherwise the dry circle once the water has begun to come. False when there is none.
        /// </summary>
        static bool SafeCircle(GameSimulation simulation, out Vector2 center, out float radius)
        {
            SeaState sea = simulation.Sea;
            if (!sea.Active || (!sea.NextShown && sea.Stage == 0))
            {
                center = Vector2.zero;
                radius = 0f;
                return false;
            }

            center = sea.NextShown ? sea.NextCenter : sea.Center;
            radius = sea.NextShown ? sea.NextRadius : sea.Radius;
            return true;
        }

        /// <summary>True for a place the AI may go: anywhere without a sea coming, else inside its safe circle.</summary>
        static bool Reachable(GameSimulation simulation, Vector2 point)
        {
            return !SafeCircle(simulation, out Vector2 center, out float radius) || (point - center).magnitude <= radius;
        }

        /// <summary>
        /// Near the edge of the safe circle, the move loses whatever would take the AI further out, so it fights
        /// from the edge (an opponent in the sea comes to it) instead of stepping into the water and running back.
        /// </summary>
        static void KeepInside(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            if (input.Move.sqrMagnitude < 0.0001f || !SafeCircle(simulation, out Vector2 center, out float radius))
            {
                return;
            }

            Vector2 away = me.Position - center;
            float distance = away.magnitude;
            if (distance < 0.01f || distance < radius - (simulation.Config.MonsterRadius * 2f))
            {
                return;
            }

            Vector2 outward = away / distance;
            float along = Vector2.Dot(input.Move, outward);
            if (along > 0f)
            {
                input.Move -= outward * along;
            }
        }

        /// <summary>
        /// When the water is coming (story 084) and the AI is outside the circle it stops at, or already in the
        /// water, heads back in, and keeps going until it is well inside; inside, it fights as ever (it used to
        /// turn back whenever it came near the edge, so near the sea it neither pulled nor fought).
        /// </summary>
        bool TryFleeSea(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            if (!SafeCircle(simulation, out Vector2 center, out float radius))
            {
                _fleeing = false;
                return false;
            }

            float distance = (me.Position - center).magnitude;
            float margin = Mathf.Min(simulation.Config.AiSeaMargin, radius * 0.5f);
            if (_fleeing ? distance <= radius - margin : distance <= radius && simulation.Sea.IsDry(me.Position))
            {
                _fleeing = false;
                return false;
            }

            _fleeing = true;
            SetGoal(Goal.Flee);
            input.Move = RouteDirection(simulation, me.Position, center);
            return true;
        }

        /// <summary>
        /// With a ticket (stories 087, 089), an empty hand and the wheel on its stand near enough: walks beside the
        /// stand and presses its board key to get on.
        /// </summary>
        bool TryRideWheel(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            WheelState wheel = simulation.Wheel;
            GameConfig config = simulation.Config;
            if (!me.HasWheelTicket || wheel.Phase != WheelPhase.OnStand || !me.HandIsFree
                || (wheel.Home - me.Position).magnitude > config.AiWheelSeekRange || !Reachable(simulation, wheel.Home))
            {
                return false;
            }

            SetGoal(Goal.Wheel);
            if (WheelState.InBoardingReach(me.Position, wheel.Home, wheel.HomePlane, config))
            {
                // Beside it: the board key, as a player's F.
                input.Board = true;
                return true;
            }

            var across = new Vector2(-wheel.HomePlane.y, wheel.HomePlane.x);
            Vector2 side = Vector2.Dot(me.Position - wheel.Home, across) >= 0f ? across : -across;
            Vector2 spot = wheel.Home + (side * (config.WheelStandHalfWidth + config.MonsterRadius + 0.5f));
            input.Move = RouteDirection(simulation, me.Position, spot);
            return true;
        }

        bool TryDodge(GameSimulation simulation, MonsterState me, float deltaTime, ref MonsterInput input)
        {
            ThrowState threat = null;
            float soonest = float.MaxValue;
            IReadOnlyList<ThrowState> throws = simulation.Throws;
            for (int i = 0; i < throws.Count; i++)
            {
                ThrowState flight = throws[i];
                if (flight.Thrower == _slot)
                {
                    continue;
                }

                float danger = simulation.Config.SpecOf(flight.Size).BlastRadius + _profile.ThreatMargin;
                float remaining = flight.Duration - flight.Elapsed;
                if ((flight.Target - me.Position).magnitude <= danger && remaining < soonest)
                {
                    soonest = remaining;
                    threat = flight;
                }
            }

            if (threat == null)
            {
                return false;
            }

            if (_reactingTo != threat.Id)
            {
                _reactingTo = threat.Id;
                _reactionTimer = _profile.ReactionSeconds;
                _noticedThreat = _random.NextDouble() < _profile.DodgeChance;
                _wantsDodgeDash = _random.NextDouble() < _profile.DodgeDashChance;
                _wantsDodgeJump = _random.NextDouble() < _profile.DodgeJumpChance;
            }

            _reactionTimer -= deltaTime;
            if (_reactionTimer > 0f || !_noticedThreat)
            {
                return false;
            }

            Vector2 away = me.Position - threat.Target;
            if (away.sqrMagnitude < 0.01f)
            {
                Vector2 path = (threat.Target - threat.Origin).normalized;
                away = new Vector2(-path.y, path.x);
            }

            input.Move = away.normalized;
            if (_wantsDodgeDash && me.Action == MonsterAction.Free && me.DashCooldown <= 0f)
            {
                input.Dash = true;
                _wantsDodgeDash = false;
            }

            // Timed so the monster is above the blast when the building comes down.
            if (_wantsDodgeJump && me.Action == MonsterAction.Free && !me.IsAirborne && soonest <= _profile.DodgeJumpLeadSeconds)
            {
                input.Jump = true;
                _wantsDodgeJump = false;
            }

            SetGoal(Goal.Dodge);
            return true;
        }

        void Attack(GameSimulation simulation, MonsterState me, MonsterState foe, float deltaTime, ref MonsterInput input)
        {
            GameConfig config = simulation.Config;
            BuildingSpec spec = config.SpecOf(simulation.Buildings[me.HeldBuilding].Size);
            float distance = (foe.Position - me.Position).magnitude;
            if (distance > spec.MaxRange * _profile.PreferredRangeFactor)
            {
                _aimTimer = 0f;
                input.Move = RouteDirection(simulation, me.Position, foe.Position);
                SetGoal(Goal.Approach);
                return;
            }

            float flightSeconds = spec.FlightSeconds(distance);
            Vector2 aim = foe.Position + (foe.Velocity * (flightSeconds * _profile.LeadFactor)) + _aimError;

            // A building in the way would take the throw (story 101): go round it rather than throw at the wall.
            BuildingSize size = simulation.Buildings[me.HeldBuilding].Size;
            if (WouldHitWall(simulation.PlanThrow(me, size, aim), foe, spec.BlastRadius))
            {
                _aimTimer = 0f;
                input.Move = RouteDirection(simulation, me.Position, foe.Position);
                SetGoal(Goal.Approach);
                return;
            }

            _standingStill = true;
            _aimTimer += deltaTime;
            input.Aim = aim;
            SetGoal(Goal.Aim);
            if (_aimTimer >= _profile.ThrowDelaySeconds)
            {
                input.Action = true;
                _aimTimer = 0f;
                _aimError = RollAimError();
            }
        }

        /// <summary>
        /// With a defence tank in hand (story 074): close in to its range, then fire whenever it is ready,
        /// leading the opponent by the shell's flight like a throw.
        /// </summary>
        void Shoot(GameSimulation simulation, MonsterState me, MonsterState foe, ref MonsterInput input)
        {
            GameConfig config = simulation.Config;
            float distance = (foe.Position - me.Position).magnitude;
            if (distance > config.TankShotRange * _profile.PreferredRangeFactor)
            {
                input.Move = RouteDirection(simulation, me.Position, foe.Position);
                SetGoal(Goal.Approach);
                return;
            }

            ShotSpec shell = config.ShellShot;
            Vector2 aim = foe.Position + (foe.Velocity * (shell.FlightSeconds(distance) * _profile.LeadFactor)) + _aimError;
            if (WouldHitWall(simulation.PlanShot(me, aim, in shell), foe, shell.HitRadius + config.MonsterRadius))
            {
                input.Move = RouteDirection(simulation, me.Position, foe.Position);
                SetGoal(Goal.Approach);
                return;
            }

            _standingStill = true;
            input.Aim = aim;
            SetGoal(Goal.Aim);
            if (me.ShotCooldown <= 0f)
            {
                input.Action = true;
                _aimError = RollAimError();
            }
        }

        /// <summary>
        /// The weapon in hand (story 076): with the hammer it closes in and swings once the foe is within
        /// reach; with the water gun it keeps to its range and shoots ahead of the foe, as with a tank.
        /// </summary>
        void UseWeapon(GameSimulation simulation, MonsterState me, MonsterState foe, ref MonsterInput input)
        {
            GameConfig config = simulation.Config;
            float distance = (foe.Position - me.Position).magnitude;
            if (me.Weapon == (int)GroundItemKind.Hammer)
            {
                SetGoal(Goal.Brawl);
                input.Aim = foe.Position;

                // A building in between takes the swing (story 101): go round it.
                if (distance > config.HammerRange - CloseEnough || simulation.StrikeBlocked(me, foe))
                {
                    input.Move = Toward(simulation, me.Position, foe.Position);
                    return;
                }

                _standingStill = true;
                input.Action = me.SlapCooldown <= 0f;
                return;
            }

            if (distance > config.WaterRange * _profile.PreferredRangeFactor)
            {
                input.Move = Toward(simulation, me.Position, foe.Position);
                SetGoal(Goal.Approach);
                return;
            }

            ShotSpec water = config.WaterShot;
            Vector2 aim = foe.Position + (foe.Velocity * (water.FlightSeconds(distance) * _profile.LeadFactor)) + _aimError;

            // At the middle of its body, so the straight stream (story 112) meets it.
            float aimHeight = foe.Height + (config.WaterBodyHeight * 0.5f);
            if (WouldHitWall(simulation.PlanWater(me, aim, aimHeight), foe, water.HitRadius + config.MonsterRadius))
            {
                input.Move = Toward(simulation, me.Position, foe.Position);
                SetGoal(Goal.Approach);
                return;
            }

            _standingStill = true;
            input.Aim = aim;
            input.AimHeight = aimHeight;
            SetGoal(Goal.Aim);
            if (me.ShotCooldown <= 0f)
            {
                input.Action = true;
                _aimError = RollAimError();
            }
        }

        /// <summary>
        /// True when a throw or shot on this path would run into a building (story 101) and burst too far from the foe
        /// to reach it.
        /// </summary>
        static bool WouldHitWall(in FlightPath path, MonsterState foe, float reach)
        {
            return path.Blocked && (path.Target - foe.Position).magnitude > reach;
        }

        /// <summary>The way toward a point: along the roads in the city, straight on the compact arena.</summary>
        static Vector2 Toward(GameSimulation simulation, Vector2 from, Vector2 to)
        {
            return simulation.Config.UseCityLayout ? RouteDirection(simulation, from, to) : (to - from).normalized;
        }

        /// <summary>
        /// Goes for a Ferris wheel ticket on the ground within a short detour (story 087), while it could still use
        /// one: no ticket yet, the wheel on its stand.
        /// </summary>
        bool TrySeekTicket(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            return simulation.Wheel.Phase == WheelPhase.OnStand && TrySeekGroundItem(simulation, me, IsTicket, simulation.Config.AiWeaponSeekRange, ref input);
        }

        /// <summary>With an empty hand, goes for the nearest weapon on the ground within a short detour (story 076).</summary>
        bool TrySeekWeapon(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            return TrySeekGroundItem(simulation, me, IsWeapon, simulation.Config.AiWeaponSeekRange, ref input);
        }

        /// <summary>With an empty pouch, goes for the nearest snack on the ground within reach of a short detour.</summary>
        bool TrySeekSnack(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            return TrySeekGroundItem(simulation, me, IsSnack, simulation.Config.AiSnackSeekRange, ref input);
        }

        static readonly Func<GroundItemKind, bool> IsTicket = GroundItem.IsTicket;
        static readonly Func<GroundItemKind, bool> IsWeapon = GroundItem.IsWeapon;
        static readonly Func<GroundItemKind, bool> IsSnack = GroundItem.IsSnack;

        /// <summary>
        /// Goes for the nearest thing on the ground of one sort that it could pick up now, closer than the range
        /// and inside its safe circle. False when there is none.
        /// </summary>
        bool TrySeekGroundItem(GameSimulation simulation, MonsterState me, Func<GroundItemKind, bool> sort, float range, ref MonsterInput input)
        {
            GroundItem nearest = null;
            float nearestDistance = range;
            IReadOnlyList<GroundItem> items = simulation.GroundItems;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem item = items[i];
                float distance = (item.Position - me.Position).magnitude;
                if (sort(item.Kind) && GameSimulation.CanTake(me, item.Kind) && distance < nearestDistance && Reachable(simulation, item.Position))
                {
                    nearest = item;
                    nearestDistance = distance;
                }
            }

            return nearest != null && GoGather(simulation, me, nearest.Position, ref input);
        }

        /// <summary>Heads for something to pick up, looking at it. Always true, so a seek can end with it.</summary>
        bool GoGather(GameSimulation simulation, MonsterState me, Vector2 spot, ref MonsterInput input)
        {
            input.Move = Toward(simulation, me.Position, spot);
            input.Aim = spot;
            SetGoal(Goal.Gather);
            return true;
        }

        /// <summary>
        /// A defence tank close by (story 074) is worth more than a building: the AI goes to the nearest one
        /// it could pull up and pulls it. False when none is near enough.
        /// </summary>
        bool TrySeekTank(GameSimulation simulation, MonsterState me, ref MonsterInput input)
        {
            GameConfig config = simulation.Config;
            int nearest = -1;
            float nearestDistance = config.AiTankSeekRange;
            for (int i = 0; i < simulation.TankCount; i++)
            {
                TankState tank = simulation.Tank(i);
                if (tank.Hidden || tank.Alert == TankTargeting.KnockedOut || simulation.TankTaken(i))
                {
                    continue;
                }

                var spot = new Vector2(tank.Position.x, tank.Position.z);
                float distance = (spot - me.Position).magnitude;
                if (distance < nearestDistance && Reachable(simulation, spot))
                {
                    nearest = i;
                    nearestDistance = distance;
                }
            }

            if (nearest < 0)
            {
                return false;
            }

            Vector3 at = simulation.Tank(nearest).Position;
            var ground = new Vector2(at.x, at.z);
            if (nearestDistance - config.TankHalfLength <= config.MonsterRadius + config.GrabReach - CloseEnough)
            {
                SetGoal(Goal.Gather);
                input.Action = true;
                input.Aim = ground;
                _standingStill = true;
                return true;
            }

            return GoGather(simulation, me, ground, ref input);
        }

        /// <summary>
        /// Eats the snack in the pouch (story 075) when hurt enough and the opponent is far enough away to
        /// leave time for it.
        /// </summary>
        bool TryEat(GameSimulation simulation, MonsterState me, MonsterState foe, ref MonsterInput input)
        {
            GameConfig config = simulation.Config;
            if (me.Pouch == MonsterState.NoItem || me.Health >= config.MaxHealth * config.AiEatBelowHealthShare
                || (foe.Position - me.Position).magnitude < config.AiEatSafeDistance)
            {
                return false;
            }

            input.UseItem = (byte)((int)ItemKind.Snack + 1);
            SetGoal(Goal.Idle);
            _standingStill = true;
            return true;
        }

        bool TryBrawl(GameSimulation simulation, MonsterState me, MonsterState foe, ref MonsterInput input)
        {
            // A foe a slap would reach were the AI facing it: as far as a slap reaches in front, and a building in
            // between takes it (stories 101, 109).
            if (me.SlapCooldown > 0f || !simulation.SlapReaches(me, foe, foe.Position - me.Position))
            {
                return false;
            }

            // A slap lands only on what is in front (story 121), and the AI slaps only a foe it has turned to: one
            // that has been in front of where it faces for as long as the drawn body takes to turn, not one it could
            // spin round to within the step ("NPC가 뒤에 있는 나를 때림. 고개를 안 돌렸음"). Until then it stands and
            // turns: its aim is on the foe. The slap has its own key (story 097).
            input.Aim = foe.Position;
            input.Slap = _facedFoeSeconds >= simulation.Config.AiSlapTurnSeconds && simulation.SlapReaches(me, foe, me.Facing);
            SetGoal(Goal.Brawl);
            return true;
        }

        void Gather(GameSimulation simulation, MonsterState me, MonsterState foe, float deltaTime, ref MonsterInput input)
        {
            _retargetTimer -= deltaTime;
            if (_targetBuilding < 0
                || simulation.Buildings[_targetBuilding].Phase != BuildingPhase.Standing
                || !GrabTargeting.CanLift(simulation.Buildings[_targetBuilding].Size, me.IsRaging)
                || simulation.BuildingPulledByAnother(_targetBuilding, me.Slot)
                || !Reachable(simulation, simulation.Buildings[_targetBuilding].Position)
                || _retargetTimer <= 0f)
            {
                _targetBuilding = ChooseBuilding(simulation, me);
                _retargetTimer = _profile.RetargetSeconds;
            }

            SetGoal(Goal.Gather);
            if (_targetBuilding < 0)
            {
                input.Move = RouteDirection(simulation, me.Position, foe.Position);
                return;
            }

            GameConfig config = simulation.Config;
            BuildingState building = simulation.Buildings[_targetBuilding];
            float edge = CollisionMath.DistanceToSquare(me.Position, building.Position, config.SpecOf(building.Size).FootprintHalfSize);
            if (edge <= config.MonsterRadius + config.GrabReach - CloseEnough)
            {
                input.Action = true;
                input.Aim = building.Position;
                _standingStill = true;
                return;
            }

            input.Move = RouteDirection(simulation, me.Position, building.Position);
        }

        static Vector2 RouteDirection(GameSimulation simulation, Vector2 from, Vector2 to)
        {
            return (CityRouter.NextWaypoint(simulation.Config.City, from, to) - from).normalized;
        }

        int ChooseBuilding(GameSimulation simulation, MonsterState me)
        {
            int best = -1;
            float bestScore = float.MinValue;
            foreach (BuildingState building in simulation.Buildings)
            {
                // A tower only while it rages (stories 081, 083, 089), and then it is worth a detour of its own;
                // nothing the sea is coming over (story 084).
                if (building.Phase != BuildingPhase.Standing || !GrabTargeting.CanLift(building.Size, me.IsRaging)
                    || simulation.BuildingPulledByAnother(building.Index, me.Slot) || !Reachable(simulation, building.Position))
                {
                    continue;
                }

                float distance = (building.Position - me.Position).magnitude;
                float tower = building.Size == BuildingSize.Huge ? simulation.Config.AiHugeBuildingScore : 0f;
                float score = SizeScore(building.Size) + tower - (distance * _profile.DistanceWeight) + (float)_random.NextDouble();
                if (score > bestScore)
                {
                    bestScore = score;
                    best = building.Index;
                }
            }

            return best;
        }

        float SizeScore(BuildingSize size)
        {
            switch (size)
            {
                case BuildingSize.Small: return _profile.SmallBuildingScore;
                case BuildingSize.Medium: return _profile.MediumBuildingScore;
                default: return _profile.LargeBuildingScore;
            }
        }

        void UpdateStuck(MonsterState me, Vector2 move, float deltaTime)
        {
            if (_sidestepTimer > 0f)
            {
                _sidestepTimer -= deltaTime;
            }

            if (_standingStill || move.sqrMagnitude < 0.01f)
            {
                _stuckTimer = 0f;
                _stuckAnchor = me.Position;
                return;
            }

            _stuckTimer += deltaTime;
            if (_stuckTimer < _profile.StuckSeconds)
            {
                return;
            }

            if ((me.Position - _stuckAnchor).magnitude < _profile.StuckDistance)
            {
                Vector2 forward = move.normalized;
                _sidestep = _random.NextDouble() < 0.5 ? new Vector2(-forward.y, forward.x) : new Vector2(forward.y, -forward.x);
                _sidestepTimer = _profile.SidestepSeconds;
                _targetBuilding = -1;
            }

            _stuckTimer = 0f;
            _stuckAnchor = me.Position;
        }

        Vector2 RollAimError()
        {
            double angle = _random.NextDouble() * System.Math.PI * 2.0;
            float radius = (float)_random.NextDouble() * _profile.AimErrorRadius;
            return new Vector2((float)System.Math.Cos(angle), (float)System.Math.Sin(angle)) * radius;
        }

        void SetGoal(Goal goal)
        {
            if (goal == CurrentGoal)
            {
                return;
            }

            CurrentGoal = goal;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Debug.isDebugBuild && !Application.isBatchMode)
            {
                Debug.Log("[AI] goal " + goal);
            }
#endif
        }
    }
}
