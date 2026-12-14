using System;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// One tank of the city's defence force. It patrols a road loop on the NavMesh, looks and listens
    /// for monsters, and when it finds one it tells the others and attacks from the place the group
    /// plan gives it. All numbers come from <see cref="DefenceConfig"/>; the fields here are what a
    /// prefab variant changes.
    /// </summary>
    public sealed class DefenceTank : MonoBehaviour
    {
        const float RepathDistance = 1.5f;
        const float PatrolSweepDegrees = 28f;
        const float PatrolSweepSpeed = 0.9f;
        const float TurretTurnDegreesPerSecond = 260f;

        static readonly int TintId = Shader.PropertyToID("_Tint");

        public NavMeshAgent Agent;
        public Rigidbody Body;
        public Transform Turret;
        public Transform Muzzle;

        [Header("Firing (story 095)")]
        [Tooltip("The pivot the hull and turret sit on: rocked when the tank fires.")]
        public Transform Rig;
        [Tooltip("The cartoon flash at the muzzle (TankFire.fbx), hidden until a shot.")]
        public GameObject MuzzleFlash;
        [Tooltip("How far a shot pushes the turret back along its barrel, in metres.")]
        public float RecoilDistance = 0.55f;
        public float RecoilSeconds = 0.34f;
        [Tooltip("How far a shot rocks the hull up on the barrel's side, in degrees.")]
        public float RockDegrees = 6f;
        public float RockSeconds = 0.45f;
        [Tooltip("Half the hull's length: the rock lifts the tank by as much as its low end would sink.")]
        public float RockHalfLength = 2.5f;
        public float FlashSeconds = 0.14f;
        [Tooltip("How long the flash is at its largest, in metres.")]
        public float FlashSize = 2.6f;
        public GameObject IconAlert;
        public GameObject IconQuestion;
        public Renderer[] Renderers;

        [Header("What a variant changes")]
        public string Kind = "Standard";
        public float SpeedFactor = 1f;
        public float SightFactor = 1f;
        public float DamageFactor = 1f;
        public Color Tint = Color.white;

        [Header("Wreck (story 099)")]
        [Tooltip("The colour a broken tank is drawn in until it goes: charred.")]
        public Color WreckTint = new Color(0.4f, 0.35f, 0.34f, 1f);

        DefenceConfig _config;
        float _fireAge = -1f;
        Vector3 _turretRest;
        bool _turretRestRead;
        Vector3[] _route;
        int _routeIndex;
        float _pauseTimer;
        float _senseTimer;
        float _lostTimer;
        float _stateTimer;
        float _fireTimer;
        float _sweepClock;
        float _searchYaw;
        Vector3 _destination;
        bool _hasDestination;
        Vector2 _investigate;
        bool _seesTarget;

        /// <summary>Position in the force, fixed for the tank's life.</summary>
        public int Id { get; private set; }

        public AlertState State { get; private set; } = AlertState.Patrol;

        /// <summary>How sure the tank is that it sees a monster, 0 to 1.</summary>
        public float Awareness { get; private set; }

        /// <summary>The monster this tank is after, or -1.</summary>
        public int TargetSlot { get; private set; } = -1;

        /// <summary>Where the target was last seen or reported.</summary>
        public Vector2 LastKnown { get; private set; }

        /// <summary>True while heading for a monster another tank reported, before seeing it itself.</summary>
        public bool Converging { get; private set; }

        /// <summary>The job the group plan gave this tank, or -1.</summary>
        public int RoleIndex { get; set; } = -1;

        /// <summary>Where the group plan wants this tank to stand.</summary>
        public Vector2 SlotPosition { get; set; }

        MaterialPropertyBlock _look;

        /// <summary>True when the tank saw its target on the last look.</summary>
        public bool SeesTarget => _seesTarget;

        /// <summary>How many shots this tank has been drawn firing. For tests.</summary>
        public int FiresShown { get; private set; }

        /// <summary>True while the muzzle flash shows. For tests.</summary>
        public bool FlashShown => MuzzleFlash != null && MuzzleFlash.activeSelf;

        /// <summary>How far the turret is pushed back now, in metres. For tests.</summary>
        public float RecoilShown { get; private set; }

        /// <summary>How far the hull is rocked now, in degrees. For tests.</summary>
        public float RockShown { get; private set; }

        /// <summary>
        /// Draws a shot (story 095 step 2): the flash at the muzzle, the turret kicked back along its barrel and
        /// sliding home, the hull rocked up on the barrel's side and settling. On every machine, for a patrolling
        /// tank's shot and for a shot from a tank in a monster's hands; the rules are not touched.
        /// </summary>
        public void PlayFire()
        {
            if (!_turretRestRead)
            {
                _turretRest = Turret.localPosition;
                _turretRestRead = true;
            }

            _fireAge = 0f;
            FiresShown++;
            ShowFire();
        }

        void LateUpdate()
        {
            if (_fireAge < 0f)
            {
                return;
            }

            _fireAge += Time.deltaTime;
            ShowFire();
        }

        void ShowFire()
        {
            float age = _fireAge;
            bool done = age >= Mathf.Max(RecoilSeconds, RockSeconds, FlashSeconds);
            RecoilShown = done ? 0f : TankFireMotion.Recoil(age, RecoilSeconds) * RecoilDistance;
            RockShown = done ? 0f : TankFireMotion.Rock(age, RockSeconds) * RockDegrees;

            // Back along the barrel, wherever the turret points.
            Vector3 barrel = Turret.localRotation * Vector3.forward;
            Turret.localPosition = _turretRest - (barrel * RecoilShown);
            if (Rig != null)
            {
                // Up on the barrel's side, about the line across it; lifted so the low end stays on the ground.
                Vector3 across = Vector3.Cross(Vector3.up, new Vector3(barrel.x, 0f, barrel.z).normalized);
                Rig.localRotation = across.sqrMagnitude > 0.001f ? Quaternion.AngleAxis(-RockShown, across) : Quaternion.identity;
                Rig.localPosition = Vector3.up * (RockHalfLength * Mathf.Sin(Mathf.Abs(RockShown) * Mathf.Deg2Rad));
            }

            if (MuzzleFlash != null)
            {
                bool flashing = age < FlashSeconds;
                if (MuzzleFlash.activeSelf != flashing)
                {
                    MuzzleFlash.SetActive(flashing);
                }

                if (flashing)
                {
                    float size = FlashSize * Mathf.Lerp(0.55f, 1f, Mathf.Sqrt(age / FlashSeconds));
                    MuzzleFlash.transform.localScale = new Vector3(size, size, size);
                }
            }

            if (done)
            {
                _fireAge = -1f;
            }
        }

        /// <summary>Seconds until this knocked-out tank comes back.</summary>
        public float RespawnTimer { get; set; }

        /// <summary>The most recent state change, as "From->To: reason".</summary>
        public string LastTransition { get; private set; } = string.Empty;

        public int TransitionCount { get; private set; }

        /// <summary>How many noises this tank has reacted to.</summary>
        public int NoisesHeard { get; private set; }

        /// <summary>How many radio reports this tank has acted on.</summary>
        public int ReportsReceived { get; private set; }

        /// <summary>Test hook: when true the tank senses and thinks but does not drive.</summary>
        public bool HoldPosition { get; set; }

        /// <summary>The route this tank patrols.</summary>
        public Vector3[] Route => _route;

        /// <summary>The index of the route point the tank is heading for.</summary>
        public int RouteIndex => _routeIndex;

        /// <summary>Ground position.</summary>
        public Vector2 Position => new Vector2(transform.position.x, transform.position.z);

        /// <summary>The direction the turret, and so the eyes, point.</summary>
        public Vector2 LookDirection
        {
            get
            {
                Vector3 forward = Turret.forward;
                return new Vector2(forward.x, forward.z).normalized;
            }
        }

        /// <summary>Raised on every state change with the previous and the new state.</summary>
        public event Action<DefenceTank, AlertState, AlertState, string> StateChanged;

        /// <summary>Gives the tank its settings and its patrol loop.</summary>
        public void Setup(DefenceConfig config, int id, Vector3[] route)
        {
            _config = config;
            Id = id;
            _route = route;
            Agent.radius = config.AgentRadius;
            Agent.height = config.AgentHeight;
            Agent.angularSpeed = config.TurnDegreesPerSecond;
            Agent.acceleration = config.Acceleration;
            Agent.stoppingDistance = 0.5f;
            Agent.autoBraking = false;
            Agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            Agent.avoidancePriority = 40 + id;
            _senseTimer = (id % 5) * (config.SenseInterval / 5f);
            _sweepClock = id * 1.7f;
            Targeted = false;
            ApplyLook();
            ShowIcons();
        }

        /// <summary>True while the tank is lit as the one a grab would take (story 096). For tests.</summary>
        public bool Targeted { get; private set; }

        /// <summary>True while the tank is drawn as a burning wreck (story 099): broken, in no one's hands, and not yet gone.</summary>
        public bool Wrecked { get; private set; }

        /// <summary>Draws the tank charred, or whole again. The smoke and flames on it are the defence force's to draw.</summary>
        public void SetWrecked(bool wrecked)
        {
            if (wrecked == Wrecked)
            {
                return;
            }

            Wrecked = wrecked;
            ApplyLook();
        }

        /// <summary>
        /// Whether a broken tank has stood as a wreck long enough to go (story 099): its time to come back started at
        /// <paramref name="respawnSeconds"/> when it broke and has run down to <paramref name="respawnTimer"/>.
        /// </summary>
        public static bool WreckIsDone(float respawnTimer, float respawnSeconds, float wreckSeconds)
        {
            return respawnTimer <= respawnSeconds - wreckSeconds;
        }

        /// <summary>The wreck goes (story 099): hidden and still where it lay until it comes back on its route.</summary>
        public void ClearWreck()
        {
            if (!Body.isKinematic)
            {
                Body.linearVelocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
                Body.isKinematic = true;
            }

            SetHidden(true);
        }

        /// <summary>Lights the tank as the one a grab would take, like a building, or puts out the light.</summary>
        public void SetTargeted(bool targeted)
        {
            if (targeted == Targeted)
            {
                return;
            }

            Targeted = targeted;
            ApplyLook();
        }

        void ApplyLook()
        {
            _look ??= new MaterialPropertyBlock();
            _look.Clear();
            _look.SetColor(TintId, Wrecked ? WreckTint : Tint);
            if (Targeted)
            {
                BuildingView.SetTargetLook(_look);
            }

            foreach (Renderer part in Renderers)
            {
                part.SetPropertyBlock(_look);
            }
        }

        /// <summary>Puts the tank back on its route at the given corner, calm and whole.</summary>
        public void ResetToRoute(int corner = 0)
        {
            CarriedBy = -1;
            SetHidden(false);
            Body.isKinematic = true;
            transform.rotation = Quaternion.identity;
            Agent.enabled = true;
            Agent.Warp(_route[corner % _route.Length]);
            _routeIndex = (corner + 1) % _route.Length;
            ForceState(AlertState.Patrol, "reset");
            Awareness = 0f;
            TargetSlot = -1;
            Converging = false;
            RoleIndex = -1;
            _seesTarget = false;
            _hasDestination = false;
            _pauseTimer = 0f;
            HoldPosition = false;
            Turret.localRotation = Quaternion.identity;
            ShowIcons();
        }

        /// <summary>Test hook: makes the tank forget everything it has noticed, where it stands.</summary>
        public void Calm()
        {
            ForceState(AlertState.Patrol, "calmed");
            Awareness = 0f;
            TargetSlot = -1;
            Converging = false;
            RoleIndex = -1;
            _seesTarget = false;
            _pauseTimer = 0f;
            ShowIcons();
        }

        /// <summary>Stops the tank where it is, for the end of a match.</summary>
        public void Halt()
        {
            if (Agent.enabled && Agent.isOnNavMesh)
            {
                Agent.ResetPath();
            }

            _hasDestination = false;
        }

        /// <summary>The tank's pose and alert state, for the state the host sends (story 073).</summary>
        public TankState Pose()
        {
            Vector3 hull = transform.eulerAngles;
            return new TankState
            {
                Position = transform.position,
                Yaw = hull.y,
                Pitch = hull.x,
                Roll = hull.z,
                TurretYaw = Turret.localEulerAngles.y,
                Alert = (byte)State,
                Hidden = Hidden
            };
        }

        /// <summary>The monster holding this tank, or -1 (story 074).</summary>
        public int CarriedBy { get; private set; } = -1;

        /// <summary>Broken in a monster's hands: not drawn until it comes back on its route (story 074).</summary>
        public bool Hidden { get; private set; }

        /// <summary>A monster has pulled the tank up: it stops thinking and driving and rides in the monster's hands.</summary>
        public void TakeInHand(int slot)
        {
            CarriedBy = slot;
            ForceState(AlertState.Disabled, "grabbed by monster " + slot);
            RespawnTimer = float.MaxValue;
            Agent.enabled = false;
            Body.isKinematic = true;
            Turret.localRotation = Quaternion.identity;
            ShowIcons();
        }

        /// <summary>The tank in hand fell apart: it is hidden until it comes back on its route after the given time.</summary>
        public void BreakInHand(float respawnSeconds)
        {
            CarriedBy = -1;
            SetHidden(true);
            RespawnTimer = respawnSeconds;
        }

        void SetHidden(bool hidden)
        {
            Hidden = hidden;
            foreach (Renderer part in Renderers)
            {
                part.enabled = !hidden;
            }

            foreach (Collider part in GetComponentsInChildren<Collider>(true))
            {
                part.enabled = !hidden;
            }
        }

        /// <summary>
        /// On a client (story 073): puts the tank where the host's state says, its turret and its alert
        /// icons with it. The tank neither drives nor falls by itself: it has no path finding and no physics.
        /// </summary>
        public void ShowMirrored(in TankState pose)
        {
            if (Agent.enabled)
            {
                Agent.enabled = false;
            }

            if (!Body.isKinematic)
            {
                Body.isKinematic = true;
            }

            transform.SetPositionAndRotation(pose.Position, Quaternion.Euler(pose.Pitch, pose.Yaw, pose.Roll));
            Turret.localRotation = Quaternion.Euler(0f, pose.TurretYaw, 0f);
            var shown = (AlertState)pose.Alert;
            if (shown != State)
            {
                State = shown;
                ShowIcons();
            }

            if (pose.Hidden != Hidden)
            {
                SetHidden(pose.Hidden);
            }
        }

        /// <summary>Test hook: places the tank and points it and its turret along a heading.</summary>
        public void PlaceForTesting(Vector2 position, float yawDegrees)
        {
            Agent.Warp(new Vector3(position.x, 0f, position.y));
            transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            Turret.localRotation = Quaternion.identity;
            _hasDestination = false;
            Agent.ResetPath();
        }

        /// <summary>One frame of thinking and driving.</summary>
        /// <param name="monsters">The authoritative monsters.</param>
        /// <param name="lineOfSight">Returns true when nothing solid is between an eye point and a monster.</param>
        /// <param name="fire">Called to shoot at a ground point.</param>
        public void Tick(float deltaTime, MonsterState[] monsters, Func<Vector3, int, bool> lineOfSight, Action<DefenceTank, Vector2> fire)
        {
            if (State == AlertState.Disabled)
            {
                return;
            }

            _stateTimer += deltaTime;
            _senseTimer -= deltaTime;
            if (_senseTimer <= 0f)
            {
                _senseTimer += _config.SenseInterval;
                Sense(monsters, lineOfSight);
            }

            switch (State)
            {
                case AlertState.Patrol:
                    Patrol(deltaTime);
                    break;

                case AlertState.Suspicious:
                    Investigate(deltaTime);
                    break;

                case AlertState.Alert:
                    Fight(deltaTime, monsters, fire);
                    break;

                case AlertState.Search:
                    Search(deltaTime);
                    break;
            }

            ShowIcons();
        }

        /// <summary>A noise reached this tank: go and look, unless it is already fighting.</summary>
        public void Hear(Vector2 point)
        {
            switch (State)
            {
                case AlertState.Patrol:
                    _investigate = point;
                    Awareness = Mathf.Max(Awareness, _config.SuspiciousAt);
                    NoisesHeard++;
                    SetState(AlertState.Suspicious, "heard a noise");
                    break;

                case AlertState.Suspicious:
                    if (!Converging)
                    {
                        _investigate = point;
                        _stateTimer = 0f;
                        NoisesHeard++;
                    }

                    break;

                case AlertState.Search:
                    LastKnown = point;
                    _stateTimer = 0f;
                    NoisesHeard++;
                    break;
            }
        }

        /// <summary>Another tank reported a monster: head for it, unless this tank is already fighting.</summary>
        public void ReceiveReport(int slot, Vector2 position)
        {
            if (State == AlertState.Alert || State == AlertState.Disabled)
            {
                return;
            }

            bool fresh = !Converging || TargetSlot != slot;
            Converging = true;
            TargetSlot = slot;
            LastKnown = position;
            _investigate = position;
            Awareness = Mathf.Max(Awareness, _config.SuspiciousAt);
            if (fresh)
            {
                ReportsReceived++;
            }

            if (State == AlertState.Patrol)
            {
                SetState(AlertState.Suspicious, "radio report");
            }
            else
            {
                _stateTimer = 0f;
            }
        }

        /// <summary>Knocks the tank out and throws it; it comes back after the respawn time.</summary>
        public void Knock(Vector3 velocity)
        {
            if (State == AlertState.Disabled)
            {
                return;
            }

            SetState(AlertState.Disabled, "knocked out");
            Converging = false;
            TargetSlot = -1;
            RoleIndex = -1;
            Awareness = 0f;
            _seesTarget = false;
            _hasDestination = false;
            Agent.enabled = false;
            Body.isKinematic = false;
            Body.linearVelocity = velocity;
            Body.angularVelocity = new Vector3(velocity.z, 2f, -velocity.x) * 0.4f;
            RespawnTimer = _config.RespawnSeconds;
            ShowIcons();
        }

        void Sense(MonsterState[] monsters, Func<Vector3, int, bool> lineOfSight)
        {
            Vector3 eye = transform.position + (Vector3.up * _config.EyeHeight);
            Vector2 eyeGround = Position;
            Vector2 look = LookDirection;
            float range = _config.ViewRange * SightFactor;
            int seen = -1;
            float nearest = float.MaxValue;
            for (int slot = 0; slot < monsters.Length; slot++)
            {
                MonsterState monster = monsters[slot];
                float distance = (monster.Position - eyeGround).magnitude;
                if (monster.Health <= 0f || distance >= nearest
                    || !PerceptionMath.InViewCone(eyeGround, look, monster.Position, _config.ViewAngleDegrees, range)
                    || !lineOfSight(eye, slot))
                {
                    continue;
                }

                seen = slot;
                nearest = distance;
            }

            _seesTarget = seen >= 0;
            float gain = _seesTarget ? PerceptionMath.SightGain(nearest, range, _config.NearSightGain, _config.FarSightGain) : 0f;
            Awareness = PerceptionMath.StepAwareness(Awareness, _seesTarget, gain, _config.AwarenessDecay, _config.SenseInterval);
            if (_seesTarget)
            {
                TargetSlot = seen;
                LastKnown = monsters[seen].Position;
                _investigate = LastKnown;
                _lostTimer = 0f;
            }
            else
            {
                _lostTimer += _config.SenseInterval;
            }

            switch (State)
            {
                case AlertState.Patrol:
                    if (Awareness >= _config.SuspiciousAt)
                    {
                        SetState(AlertState.Suspicious, "glimpsed a monster");
                    }

                    break;

                case AlertState.Suspicious:
                case AlertState.Search:
                    if (_seesTarget && Awareness >= 1f)
                    {
                        Converging = false;
                        _fireTimer = _config.FireIntervalSeconds * 0.5f;
                        SetState(AlertState.Alert, "monster in sight");
                    }

                    break;

                case AlertState.Alert:
                    if (_lostTimer >= _config.LoseSightSeconds)
                    {
                        Awareness = Mathf.Min(Awareness, 0.7f);
                        RoleIndex = -1;
                        SetState(AlertState.Search, "lost sight");
                    }

                    break;
            }
        }

        void Patrol(float deltaTime)
        {
            // The turret sweeps from side to side, so the tank looks around as it drives.
            _sweepClock += deltaTime;
            float sweep = Mathf.Sin(_sweepClock * PatrolSweepSpeed) * PatrolSweepDegrees;
            Turret.localRotation = Quaternion.RotateTowards(Turret.localRotation, Quaternion.Euler(0f, sweep, 0f), TurretTurnDegreesPerSecond * deltaTime);

            if (_pauseTimer > 0f)
            {
                _pauseTimer -= deltaTime;
                return;
            }

            Vector3 goal = _route[_routeIndex];
            if ((new Vector2(goal.x, goal.z) - Position).magnitude <= _config.WaypointReach)
            {
                _routeIndex = (_routeIndex + 1) % _route.Length;
                _pauseTimer = _config.PatrolPauseSeconds;
                return;
            }

            Drive(goal, _config.PatrolSpeed);
        }

        void Investigate(float deltaTime)
        {
            Vector2 goal = Converging && RoleIndex >= 0 ? SlotPosition : _investigate;
            AimTurret(_investigate, deltaTime);
            Drive(new Vector3(goal.x, 0f, goal.y), _config.ChaseSpeed);
            bool arrived = (goal - Position).magnitude <= _config.WaypointReach;
            if ((arrived || _stateTimer >= _config.InvestigateSeconds) && Awareness < _config.SuspiciousAt && _stateTimer >= 1f)
            {
                Converging = false;
                TargetSlot = -1;
                RoleIndex = -1;
                SetState(AlertState.Patrol, "found nothing");
            }
            else if (_stateTimer >= _config.InvestigateSeconds * 2f && !_seesTarget)
            {
                Converging = false;
                TargetSlot = -1;
                RoleIndex = -1;
                Awareness = 0f;
                SetState(AlertState.Patrol, "gave up looking");
            }
        }

        void Fight(float deltaTime, MonsterState[] monsters, Action<DefenceTank, Vector2> fire)
        {
            Vector2 target = _seesTarget && TargetSlot >= 0 ? monsters[TargetSlot].Position : LastKnown;
            AimTurret(target, deltaTime);
            Vector2 stand = RoleIndex >= 0 ? SlotPosition : Position;
            Drive(new Vector3(stand.x, 0f, stand.y), _config.ChaseSpeed);

            _fireTimer -= deltaTime;
            bool mayFire = RoleIndex < 0 || _config.Roles[Mathf.Min(RoleIndex, _config.Roles.Length - 1)].Fires;
            if (_fireTimer <= 0f && mayFire && _seesTarget && (target - Position).magnitude <= _config.FireRange)
            {
                _fireTimer = _config.FireIntervalSeconds;
                fire(this, target);
            }
        }

        void Search(float deltaTime)
        {
            bool arrived = (LastKnown - Position).magnitude <= _config.WaypointReach;
            if (arrived)
            {
                // Nothing here: turn the turret all the way round, looking.
                _searchYaw += _config.SearchTurnDegreesPerSecond * deltaTime;
                Turret.localRotation = Quaternion.Euler(0f, _searchYaw, 0f);
            }
            else
            {
                AimTurret(LastKnown, deltaTime);
                Drive(new Vector3(LastKnown.x, 0f, LastKnown.y), _config.ChaseSpeed);
            }

            if (_stateTimer >= _config.SearchSeconds)
            {
                TargetSlot = -1;
                Awareness = 0f;
                SetState(AlertState.Patrol, "search timed out");
            }
        }

        void AimTurret(Vector2 point, float deltaTime)
        {
            Vector2 to = point - Position;
            if (to.sqrMagnitude < 0.01f)
            {
                return;
            }

            Quaternion goal = Quaternion.LookRotation(new Vector3(to.x, 0f, to.y));
            Turret.rotation = Quaternion.RotateTowards(Turret.rotation, goal, TurretTurnDegreesPerSecond * deltaTime);
            _searchYaw = Turret.localEulerAngles.y;
        }

        void Drive(Vector3 goal, float speed)
        {
            if (HoldPosition || !Agent.enabled || !Agent.isOnNavMesh)
            {
                return;
            }

            Agent.speed = speed * SpeedFactor;
            if (!_hasDestination || (goal - _destination).sqrMagnitude > RepathDistance * RepathDistance)
            {
                _destination = goal;
                _hasDestination = true;
                Agent.SetDestination(goal);
            }
        }

        bool SetState(AlertState next, string reason)
        {
            if (next == State)
            {
                return false;
            }

            if (!AlertRules.CanTransition(State, next))
            {
                Debug.LogWarning("[Defence] tank " + Id + " refused " + State + "->" + next + " (" + reason + ")");
                return false;
            }

            ForceState(next, reason);
            return true;
        }

        void ForceState(AlertState next, string reason)
        {
            AlertState previous = State;
            State = next;
            _stateTimer = 0f;
            _lostTimer = 0f;
            _hasDestination = false;
            if (previous == next)
            {
                return;
            }

            TransitionCount++;
            LastTransition = previous + "->" + next + ": " + reason;
            StateChanged?.Invoke(this, previous, next, reason);
        }

        void ShowIcons()
        {
            bool alert = State == AlertState.Alert;
            bool wondering = State == AlertState.Suspicious || State == AlertState.Search;
            if (IconAlert.activeSelf != alert)
            {
                IconAlert.SetActive(alert);
            }

            if (IconQuestion.activeSelf != wondering)
            {
                IconQuestion.SetActive(wondering);
            }
        }
    }
}
