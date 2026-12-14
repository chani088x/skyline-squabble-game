using System;
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace SkylineSquabble.App
{
    /// <summary>
    /// The city's defence force in single-player matches: toy tanks that patrol the roads on a NavMesh
    /// baked at start-up, notice monsters by sight and sound, call each other in by radio, surround the
    /// monster in the roles the config lists, and lob shells at it. Monsters flatten them by walking
    /// over them or dropping a building nearby. The force exists only on the machine that runs the
    /// rules, and only shell hits reach the rules, through <see cref="GameSimulation.ApplyHazardHit"/>.
    /// </summary>
    /// <remarks>
    /// Runs after the view (story 073): a LAN client draws its tanks from the frame the view has just
    /// chosen, not the one before. The simulation has ticked by then too (NetSession runs at -50).
    /// </remarks>
    [DefaultExecutionOrder(50)]
    public sealed class DefenceForce : MonoBehaviour
    {
        const int ShellPoolSize = 12;
        const int LogCapacity = 64;
        const int ConeSegments = 16;
        const float PlanInterval = 0.3f;
        const float MaximumStep = 0.1f;
        const float NavSampleRange = 14f;
        const float OverflowAngleStep = 35f;
        const float SafeRespawnDistance = 30f;
        const float LoudLandingSpeed = 15f;
        const int IgnoreRaycastLayer = 2;

        static readonly Color PatrolColor = new Color(0.45f, 0.95f, 0.5f, 0.9f);
        static readonly Color SuspiciousColor = new Color(1f, 0.9f, 0.3f, 0.9f);
        static readonly Color AlertColor = new Color(1f, 0.3f, 0.3f, 0.95f);
        static readonly Color SearchColor = new Color(1f, 0.6f, 0.25f, 0.9f);
        static readonly Color ShellMarkerColor = new Color(1f, 0.25f, 0.2f, 0.85f);
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public GameFlow Flow;
        public GameConfig Game;
        public DefenceConfig Config;
        public DefenceTank[] TankPrefabs;
        public int[] VariantPattern = { 0, 0, 1, 0, 2, 1 };
        public ParticleFx Particles;
        public AudioDirector Audio;
        public MeshRenderer ShellPrefab;
        public MeshRenderer MarkerPrefab;
        public MeshRenderer RubblePrefab;
        public Material LineMaterial;

        sealed class Shell
        {
            public Transform Body;
            public Transform Marker;
            public Vector3 From;
            public Vector3 To;
            public float Elapsed;
            public float Seconds;
            public float Arc;
            public float Damage;

            /// <summary>True for a tank's own shell on the host, which judges its hits; a monster's shot is judged by the rules.</summary>
            public bool Hurts;
            public bool Active;

            /// <summary>The building a tank's own shell runs into on the host (story 101), or -1.</summary>
            public int Blocker;
        }

        /// <summary>
        /// A tank event waiting to go into the rules' state (story 073). They wait for the force's next frame:
        /// a building's landing knocks tanks over while the host is going through that frame's events, and
        /// an event added then broke its loop.
        /// </summary>
        struct PendingTankEvent
        {
            public SimEventKind Kind;
            public int Tank;
            public int Slot;
            public Vector3 From;
            public Vector2 At;

            /// <summary>For a shot, its path as it really flies (story 101).</summary>
            public FlightPath Path;
        }

        readonly List<PendingTankEvent> _pending = new List<PendingTankEvent>(8);

        sealed class Rubble
        {
            public GameObject Root;
            public NavMeshObstacle Obstacle;
            public float Timer;
        }

        readonly List<DefenceTank> _tanks = new List<DefenceTank>();
        readonly List<Shell> _shells = new List<Shell>();
        readonly List<Rubble> _rubble = new List<Rubble>();
        readonly List<string> _log = new List<string>(LogCapacity);
        readonly List<LineRenderer> _coneLines = new List<LineRenderer>();
        readonly List<LineRenderer> _pathLines = new List<LineRenderer>();
        readonly System.Diagnostics.Stopwatch _stopwatch = new System.Diagnostics.Stopwatch();
        readonly Vector2[] _memberPositions = new Vector2[32];
        readonly Vector2[] _slotPositions = new Vector2[32];
        readonly int[] _assignment = new int[32];
        readonly DefenceTank[] _members = new DefenceTank[32];
        readonly Vector3[] _conePoints = new Vector3[ConeSegments + 3];
        NavMeshData _navData;
        NavMeshDataInstance _navInstance;
        Func<Vector3, int, bool> _lineOfSight;
        Action<DefenceTank, Vector2> _fire;
        GameSimulation _simulation;
        MatchPhase _lastPhase = MatchPhase.Waiting;
        bool _deployed;

        /// <summary>
        /// True on a client of a LAN match (story 073): the tanks are drawn where the host's state says,
        /// and shells fly from its events; nothing is decided here.
        /// </summary>
        bool _mirroring;
        float _planTimer;
        MaterialPropertyBlock _block;

        /// <summary>True once the NavMesh has been baked and the tanks exist.</summary>
        public bool NavMeshReady { get; private set; }

        /// <summary>Test hook: set false before a match to play it without the defence force.</summary>
        public bool EnabledForSession { get; set; } = true;

        /// <summary>Test hook: when true no tank can see a monster, so the camera can watch one drive.</summary>
        public bool BlindForTesting { get; set; }

        /// <summary>Test hook: a tank fires at a point now, as it does at a monster it sees there (story 101's pictures).</summary>
        public void FireForTesting(DefenceTank tank, Vector2 target)
        {
            Fire(tank, target);
        }

        /// <summary>True while the tanks are in play.</summary>
        public bool Deployed => _deployed;

        /// <summary>True while this machine only draws the host's tanks (a client of a LAN match). For tests.</summary>
        public bool Mirroring => _mirroring;

        /// <summary>How many shells a client has flown from the host's events. For tests.</summary>
        public int MirroredShells { get; private set; }

        /// <summary>When true, each tank's view cone and path are drawn and its state changes are logged.</summary>
        public bool DebugView { get; set; }

        public IReadOnlyList<DefenceTank> Tanks => _tanks;

        /// <summary>The most recent state changes of all tanks, oldest first.</summary>
        public IReadOnlyList<string> TransitionLog => _log;

        /// <summary>Tanks flattened by each monster since the match began.</summary>
        public int[] Flattened { get; } = new int[GameSimulation.MaxPlayers];

        /// <summary>
        /// Lights the tank a grab would take (story 096), by its index in <see cref="Tanks"/>, and puts out the
        /// others; -1 for none.
        /// </summary>
        public void MarkTarget(int tank)
        {
            for (int i = 0; i < _tanks.Count; i++)
            {
                _tanks[i].SetTargeted(i == tank && !_tanks[i].Hidden);
            }
        }

        public int ShellsFired { get; private set; }
        public int ShellsHit { get; private set; }
        public int NoiseCount { get; private set; }
        public Vector2 LastNoise { get; private set; }

        /// <summary>How many rubble piles are blocking roads right now.</summary>
        public int ActiveRubble { get; private set; }

        /// <summary>Milliseconds the last frame of defence AI took, and the worst frame so far.</summary>
        public float LastThinkMilliseconds { get; private set; }
        public float PeakThinkMilliseconds { get; private set; }

        /// <summary>How long the NavMesh bake took.</summary>
        public float BakeSeconds { get; private set; }

        /// <summary>Raised with the slot of the monster that flattened a tank.</summary>
        public event Action<int> TankFlattened;

        void Awake()
        {
            _lineOfSight = HasLineOfSight;
            _fire = Fire;
            _block = new MaterialPropertyBlock();
        }

        IEnumerator Start()
        {
            Flow.View.EventRaised += OnSimEvent;
            if (Config == null || !Config.Enabled || Game.City == null)
            {
                yield break;
            }

            float started = Time.realtimeSinceStartup;
            yield return BakeNavMesh();
            BakeSeconds = Time.realtimeSinceStartup - started;
            CreateTanks();
            CreateShells();
            NavMeshReady = true;
        }

        void OnDestroy()
        {
            if (Flow != null && Flow.View != null)
            {
                Flow.View.EventRaised -= OnSimEvent;
            }

            if (_navInstance.valid)
            {
                NavMesh.RemoveNavMeshData(_navInstance);
            }
        }

        // ---- set-up

        /// <summary>
        /// Bakes the walkable ground at run time from the city data: one flat box for the ground and one
        /// unwalkable box for every building and fixed structure. No scene geometry is read, so the
        /// result is the same on every run.
        /// </summary>
        IEnumerator BakeNavMesh()
        {
            CityLayout city = Game.City;
            float half = CityLayout.RingRoad + CityLayout.RoadWidth;
            var sources = new List<NavMeshBuildSource>(city.Buildings.Length + city.Blockers.Length + 1)
            {
                BoxSource(new Vector3(0f, -0.5f, 0f), new Vector3(half * 2f, 1f, half * 2f), 0)
            };
            int notWalkable = NavMesh.GetAreaFromName("Not Walkable");
            foreach (BuildingPlacement building in city.Buildings)
            {
                BuildingSpec spec = Game.SpecOf(building.Size);
                sources.Add(BoxSource(
                    new Vector3(building.Position.x, spec.Height * 0.5f, building.Position.y),
                    new Vector3(spec.FootprintHalfSize * 2f, spec.Height, spec.FootprintHalfSize * 2f),
                    notWalkable));
            }

            foreach (StaticBlocker blocker in city.Blockers)
            {
                float height = Mathf.Max(blocker.Height, Config.AgentHeight + 1f);
                sources.Add(BoxSource(
                    new Vector3(blocker.Center.x, height * 0.5f, blocker.Center.y),
                    new Vector3(blocker.HalfSize.x * 2f, height, blocker.HalfSize.y * 2f),
                    notWalkable));
            }

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = Config.AgentRadius;
            settings.agentHeight = Config.AgentHeight;
            settings.agentClimb = 0.4f;
            settings.agentSlope = 30f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = Config.AgentRadius / 3f;
            var bounds = new Bounds(Vector3.zero, new Vector3((half * 2f) + 10f, 80f, (half * 2f) + 10f));
            _navData = new NavMeshData(settings.agentTypeID);
            _navInstance = NavMesh.AddNavMeshData(_navData);
            yield return NavMeshBuilder.UpdateNavMeshDataAsync(_navData, settings, sources, bounds);
        }

        static NavMeshBuildSource BoxSource(Vector3 center, Vector3 size, int area)
        {
            return new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = size,
                transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                area = area
            };
        }

        void CreateTanks()
        {
            var random = new System.Random(Game.CitySeed + 77);
            for (int i = 0; i < Config.TankCount; i++)
            {
                DefenceTank prefab = TankPrefabs[VariantPattern[i % VariantPattern.Length] % TankPrefabs.Length];
                DefenceTank tank = Instantiate(prefab, transform);
                tank.name = "Tank_" + i + "_" + tank.Kind;
                tank.Setup(Config, i, BuildRoute(random, i));
                tank.StateChanged += OnTankStateChanged;
                tank.gameObject.SetActive(false);
                _tanks.Add(tank);

                // The input tries each tank's body and the air above it itself: the crosshair on a tank is on it
                // (story 096).
                if (Flow != null && Flow.LocalInput != null && tank.TryGetComponent(out BoxCollider body))
                {
                    Flow.LocalInput.AimTanks.Add(body);
                }
            }
        }

        /// <summary>A patrol loop made up for each tank: the corners of a rectangle of city blocks.</summary>
        Vector3[] BuildRoute(System.Random random, int index)
        {
            const int Lines = CityLayout.BlocksPerSide + 1;
            int width = random.Next(Config.PatrolBlocksMin, Config.PatrolBlocksMax + 1);
            int height = random.Next(Config.PatrolBlocksMin, Config.PatrolBlocksMax + 1);

            // Spread the loops over the map: each tank starts from its own sixth of the city.
            int column = index % 3;
            int row = (index / 3) % 2;
            int x0 = Mathf.Clamp((column * 3) + random.Next(0, 2), 0, Lines - 1 - width);
            int z0 = Mathf.Clamp((row * 5) + random.Next(0, 3), 0, Lines - 1 - height);
            float left = RoadLine(x0);
            float right = RoadLine(x0 + width);
            float bottom = RoadLine(z0);
            float top = RoadLine(z0 + height);
            return new[]
            {
                OnNavMesh(new Vector2(left, bottom)),
                OnNavMesh(new Vector2(right, bottom)),
                OnNavMesh(new Vector2(right, top)),
                OnNavMesh(new Vector2(left, top))
            };
        }

        static float RoadLine(int index)
        {
            return (index - (CityLayout.BlocksPerSide * 0.5f)) * CityLayout.Pitch;
        }

        /// <summary>The nearest point tanks can drive on.</summary>
        public static Vector3 OnNavMesh(Vector2 point)
        {
            var world = new Vector3(point.x, 0f, point.y);
            return NavMesh.SamplePosition(world, out NavMeshHit hit, NavSampleRange, NavMesh.AllAreas) ? hit.position : world;
        }

        void CreateShells()
        {
            for (int i = 0; i < ShellPoolSize; i++)
            {
                MeshRenderer body = Instantiate(ShellPrefab, transform);
                MeshRenderer marker = Instantiate(MarkerPrefab, transform);
                SetColor(marker, ShellMarkerColor);
                body.gameObject.SetActive(false);
                marker.gameObject.SetActive(false);
                _shells.Add(new Shell { Body = body.transform, Marker = marker.transform });
            }
        }

        // ---- per frame

        void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || AUTOTEST
            // A view for whoever is working on the tanks, not for players (SEC-010).
            if (Keyboard.current != null && Keyboard.current.f4Key.wasPressedThisFrame)
            {
                DebugView = !DebugView;
            }
#endif

            // The machine running the rules drives the tanks, in a game alone or as a LAN room's host;
            // a LAN client draws the host's (story 073; until then the force stayed out of LAN matches).
            NetSession session = Flow.Session;
            bool host = session != null && session.Simulation != null;
            bool mirror = session != null && session.Simulation == null && Flow.View.InSession;
            bool hasMatch = NavMeshReady && EnabledForSession && (host || mirror);
            if (hasMatch != _deployed || (hasMatch && mirror != _mirroring))
            {
                Deploy(hasMatch, mirror);
            }

            UpdateDebugLines();
            if (!hasMatch)
            {
                _lastPhase = MatchPhase.Waiting;
                return;
            }

            if (_mirroring)
            {
                MirrorUpdate();
                return;
            }

            _simulation = session.Simulation;
            SendPending();
            MatchPhase phase = _simulation.Phase;
            if (phase != _lastPhase)
            {
                if (phase == MatchPhase.Countdown)
                {
                    ResetForce();
                }
                else if (phase == MatchPhase.Finished)
                {
                    foreach (DefenceTank tank in _tanks)
                    {
                        tank.Halt();
                    }

                    // Shells stop moving once the round is over; left alone they would hang in the air,
                    // with their landing rings on the ground, behind the result screen.
                    ClearShells();
                }

                _lastPhase = phase;
            }

            SyncHands(_simulation.Monsters, null);
            Publish();
            FaceIconsToCamera();
            if (phase != MatchPhase.Fighting || Flow.IsPaused)
            {
                return;
            }

            float deltaTime = Mathf.Min(Time.deltaTime, MaximumStep);
            _stopwatch.Restart();
            MonsterState[] monsters = _simulation.Monsters;
            foreach (DefenceTank tank in _tanks)
            {
                if (_pulled[tank.Id])
                {
                    // Being pulled up: it stops where it is.
                    tank.Halt();
                    continue;
                }

                if (tank.State == AlertState.Disabled)
                {
                    tank.RespawnTimer -= deltaTime;

                    // A wreck lies burning a while, then goes in a puff of smoke (story 099).
                    if (!tank.Hidden && tank.CarriedBy < 0 && DefenceTank.WreckIsDone(tank.RespawnTimer, Config.RespawnSeconds, Config.WreckSeconds))
                    {
                        tank.ClearWreck();
                    }

                    if (tank.RespawnTimer <= 0f)
                    {
                        // Never back in the water (story 084): with its whole loop under, it waits a moment more.
                        int corner = SafeRouteIndex(tank, monsters, _simulation.Sea);
                        if (corner < 0)
                        {
                            tank.RespawnTimer = 1f;
                        }
                        else
                        {
                            tank.ResetToRoute(corner);
                        }
                    }

                    continue;
                }

                tank.Tick(deltaTime, monsters, _lineOfSight, _fire);
            }

            Flatten(monsters);
            _planTimer -= deltaTime;
            if (_planTimer <= 0f)
            {
                _planTimer = PlanInterval;
                Plan(monsters);
            }

            _stopwatch.Stop();
            LastThinkMilliseconds = (float)_stopwatch.Elapsed.TotalMilliseconds;
            PeakThinkMilliseconds = Mathf.Max(PeakThinkMilliseconds, LastThinkMilliseconds);

            StepShells(deltaTime, monsters);
            StepRubble(deltaTime);
        }

        void Deploy(bool deployed, bool mirror)
        {
            _deployed = deployed;
            _mirroring = deployed && mirror;
            foreach (DefenceTank tank in _tanks)
            {
                tank.gameObject.SetActive(deployed);
            }

            _pending.Clear();
            if (deployed && !_mirroring)
            {
                ResetForce();
            }
            else
            {
                ClearShellsAndRubble();
            }
        }

        readonly bool[] _pulled = new bool[GameSimulation.MaxTanks];

        /// <summary>
        /// Tanks in monsters' hands (story 074), from the rules' state on the host or the drawn state on a
        /// client: a tank taken in hand stops and rides at its holder's hands; one no longer held fell apart
        /// and is hidden until its time to come back. The rules decide all of it; this only follows.
        /// </summary>
        void SyncHands(MonsterState[] monsters, Snapshot? drawn)
        {
            // One copy of the drawn state: reading drawn.Value copies the whole state each time.
            bool fromDrawn = drawn.HasValue;
            Snapshot frame = fromDrawn ? drawn.Value : default;
            int count = fromDrawn ? frame.MonsterCount : monsters.Length;
            for (int i = 0; i < _tanks.Count; i++)
            {
                DefenceTank tank = _tanks[i];
                int holder = -1;
                _pulled[i] = false;
                for (int slot = 0; slot < count; slot++)
                {
                    int held = fromDrawn ? frame.Monster(slot).HeldTank : monsters[slot].HeldTank;
                    int pulled = fromDrawn ? frame.Monster(slot).GrabTank : monsters[slot].GrabTank;
                    holder = held == i ? slot : holder;
                    _pulled[i] |= pulled == i;
                }

                if (!fromDrawn)
                {
                    if (holder >= 0 && tank.CarriedBy != holder)
                    {
                        tank.TakeInHand(holder);
                    }
                    else if (holder < 0 && tank.CarriedBy >= 0)
                    {
                        tank.BreakInHand(Config.RespawnSeconds);
                    }
                }

                if (holder >= 0 && holder < Flow.View.Monsters.Length)
                {
                    Flow.View.Monsters[holder].GetCarryPose(out Vector3 position, out Quaternion rotation);
                    tank.transform.SetPositionAndRotation(position, rotation);
                }

                ShowWreck(tank, i, holder);
            }
        }

        /// <summary>How long each tank has been drawn as a wreck, in seconds (story 099).</summary>
        readonly float[] _wreckAge = new float[GameSimulation.MaxTanks];

        /// <summary>A wreck needs to have lain this long for its going to puff; less is a tank breaking in hand, which puffs by itself.</summary>
        const float WreckPuffAfterSeconds = 0.5f;

        /// <summary>
        /// A broken tank on the ground, on every machine (story 099): drawn charred with cartoon smoke and flames
        /// rising from it, and a puff of smoke when it goes. The host decides when it goes; a client follows the
        /// tank's state.
        /// </summary>
        void ShowWreck(DefenceTank tank, int index, int holder)
        {
            bool wreck = tank.gameObject.activeSelf && tank.State == AlertState.Disabled && holder < 0 && !tank.Hidden && !_pulled[index];
            if (!wreck && tank.Wrecked && tank.Hidden && _wreckAge[index] >= WreckPuffAfterSeconds)
            {
                Vector3 at = tank.transform.position;
                Particles.Poof(at + Vector3.up, 1f);
                Audio.PlayAt(AudioDirector.Cue.BubblePop, at);
                WrecksCleared++;
            }

            tank.SetWrecked(wreck);
            _wreckAge[index] = wreck ? _wreckAge[index] + Time.deltaTime : 0f;
            if (wreck)
            {
                Particles.Burn(tank.transform.position + (Vector3.up * 1.2f), Time.deltaTime);
            }
        }

        /// <summary>How many wrecks this machine has seen go in a puff. For tests.</summary>
        public int WrecksCleared { get; private set; }

        /// <summary>Puts the tank events of the last frame into the rules' state, which sends them to the clients.</summary>
        void SendPending()
        {
            foreach (PendingTankEvent pending in _pending)
            {
                switch (pending.Kind)
                {
                    case SimEventKind.TankFired:
                        _simulation.RaiseTankFired(pending.Tank, in pending.Path);
                        break;
                    case SimEventKind.TankAlert:
                        _simulation.RaiseTankAlert(pending.Tank, pending.Slot, pending.At);
                        break;
                    default:
                        _simulation.RaiseTankFlattened(pending.Tank, pending.Slot, pending.At);
                        break;
                }
            }

            _pending.Clear();
        }

        void Report(SimEventKind kind, DefenceTank tank, int slot, Vector3 from, Vector2 at)
        {
            if (!_mirroring)
            {
                _pending.Add(new PendingTankEvent { Kind = kind, Tank = tank.Id, Slot = slot, From = from, At = at });
            }
        }

        /// <summary>A tank's shot, for the clients to fly the same way (story 073), cut short where it was (story 101).</summary>
        void ReportShot(DefenceTank tank, in FlightPath path)
        {
            if (!_mirroring)
            {
                _pending.Add(new PendingTankEvent { Kind = SimEventKind.TankFired, Tank = tank.Id, Slot = -1, Path = path });
            }
        }

        /// <summary>Writes every tank's pose into the rules' state, which carries it to the clients (story 073).</summary>
        void Publish()
        {
            _simulation.SetTankCount(_tanks.Count);
            for (int i = 0; i < _tanks.Count; i++)
            {
                TankState pose = _tanks[i].Pose();
                _simulation.SetTank(i, in pose);
            }
        }

        /// <summary>
        /// A client's frame (story 073): each tank where the drawn state has it, blended like the monsters;
        /// the shells the host's events started fly on, and land with their dust and sound but hurt nobody
        /// here: the host judges every hit.
        /// </summary>
        void MirrorUpdate()
        {
            Snapshot frame = Flow.View.DrawnFrame;
            MatchPhase phase = frame.MatchPhase;
            if (phase != _lastPhase)
            {
                if (phase == MatchPhase.Countdown)
                {
                    ClearShellsAndRubble();
                }
                else if (phase == MatchPhase.Finished)
                {
                    ClearShells();
                }

                _lastPhase = phase;
            }

            FaceIconsToCamera();
            int shown = Mathf.Min(frame.TankCount, _tanks.Count);
            for (int i = 0; i < _tanks.Count; i++)
            {
                bool present = i < shown;
                if (_tanks[i].gameObject.activeSelf != present)
                {
                    _tanks[i].gameObject.SetActive(present);
                }

                if (present)
                {
                    _tanks[i].ShowMirrored(frame.Tank(i).ToState());
                }
            }

            SyncHands(null, frame);
            float deltaTime = Mathf.Min(Time.deltaTime, MaximumStep);
            StepShells(deltaTime, null);
            StepRubble(deltaTime);
        }

        /// <summary>A client acts on what the host's tanks did: a shot to fly, an alarm for its own player, a flattening to hear.</summary>
        void MirrorEvent(in SimEvent simEvent)
        {
            switch (simEvent.Kind)
            {
                case SimEventKind.TankFired:
                    if (SpawnShell(new Vector3(simEvent.A.x, simEvent.Value2, simEvent.A.y), new Vector3(simEvent.B.x, simEvent.Value4, simEvent.B.y), simEvent.Value, 0f, simEvent.Value3, false) != null)
                    {
                        MirroredShells++;
                    }

                    if (simEvent.Building >= 0 && simEvent.Building < _tanks.Count)
                    {
                        ShowFire(_tanks[simEvent.Building]);
                    }

                    break;

                case SimEventKind.ShotFired:
                case SimEventKind.TankGrabbed:
                case SimEventKind.TankBroken:
                    ShowHandEvent(in simEvent);
                    break;

                case SimEventKind.TankAlert:
                    if (simEvent.Other == Flow.View.LocalSlot && simEvent.Building < _tanks.Count)
                    {
                        Audio.PlayAt(AudioDirector.Cue.TankAlert, _tanks[simEvent.Building].transform.position);
                    }

                    break;

                case SimEventKind.TankFlattened:
                {
                    var position = new Vector3(simEvent.A.x, 0f, simEvent.A.y);
                    Particles.Dust(position, 10, 1.4f);
                    Audio.PlayAt(AudioDirector.Cue.CarKick, position);
                    break;
                }

                case SimEventKind.ThrowLanded:
                    AddRubble(simEvent.A, Game.SpecOf((BuildingSize)simEvent.Size).BlastRadius * Config.RubbleRadiusFactor);
                    break;
            }
        }

        /// <summary>Test hook: puts every tank back on its patrol and clears shells, rubble and counters.</summary>
        public void Redeploy()
        {
            ResetForce();
        }

        void ResetForce()
        {
            MonsterState[] monsters = Flow.Session.Simulation.Monsters;
            foreach (DefenceTank tank in _tanks)
            {
                tank.gameObject.SetActive(true);
                tank.ResetToRoute(Mathf.Max(0, SafeRouteIndex(tank, monsters, Flow.Session.Simulation.Sea)));
            }

            ClearShellsAndRubble();
            Array.Clear(Flattened, 0, Flattened.Length);
            ShellsFired = 0;
            ShellsHit = 0;
            NoiseCount = 0;
            PeakThinkMilliseconds = 0f;
            _planTimer = 0f;
        }

        /// <summary>Test hook: takes every tank but the listed ones out of play until the next match.</summary>
        public void BenchAllExcept(params DefenceTank[] keep)
        {
            foreach (DefenceTank tank in _tanks)
            {
                if (Array.IndexOf(keep, tank) >= 0)
                {
                    continue;
                }

                tank.Knock(Vector3.zero);
                tank.RespawnTimer = float.PositiveInfinity;

                // Hidden too, so a client, which draws every tank the host sends, draws no wreck there (story 099).
                tank.ClearWreck();
                tank.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// The corner of a tank's loop farthest from the monsters, so it does not appear under one, and out of the
        /// water and its next rise (story 084); -1 when the water has every corner.
        /// </summary>
        static int SafeRouteIndex(DefenceTank tank, MonsterState[] monsters, SeaState sea)
        {
            int best = -1;
            float bestDistance = -1f;
            for (int i = 0; i < tank.Route.Length; i++)
            {
                var corner = new Vector2(tank.Route[i].x, tank.Route[i].z);
                if (!sea.IsSafe(corner))
                {
                    continue;
                }

                float nearest = float.MaxValue;
                foreach (MonsterState monster in monsters)
                {
                    nearest = Mathf.Min(nearest, (monster.Position - corner).magnitude);
                }

                if (i == 0 && nearest >= SafeRespawnDistance)
                {
                    return 0;
                }

                if (nearest > bestDistance)
                {
                    bestDistance = nearest;
                    best = i;
                }
            }

            return best;
        }

        void ClearShells()
        {
            foreach (Shell shell in _shells)
            {
                shell.Active = false;
                shell.Body.gameObject.SetActive(false);
                shell.Marker.gameObject.SetActive(false);
            }
        }

        /// <summary>How many shells or landing rings are showing. For tests.</summary>
        public int VisibleShellParts
        {
            get
            {
                int count = 0;
                foreach (Shell shell in _shells)
                {
                    count += (shell.Body.gameObject.activeSelf ? 1 : 0) + (shell.Marker.gameObject.activeSelf ? 1 : 0);
                }

                return count;
            }
        }

        void ClearShellsAndRubble()
        {
            ClearShells();

            foreach (Rubble rubble in _rubble)
            {
                rubble.Timer = 0f;
                rubble.Root.SetActive(false);
            }

            ActiveRubble = 0;
        }

        // ---- senses

        /// <summary>True when nothing solid stands between an eye point and a monster's chest.</summary>
        bool HasLineOfSight(Vector3 eye, int slot)
        {
            if (BlindForTesting)
            {
                return false;
            }

            MonsterView view = Flow.View.Monsters[slot];
            Vector3 chest = view.transform.position + (Vector3.up * Config.TargetHeight);
            if (!Physics.Linecast(eye, chest, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            return hit.collider.GetComponentInParent<MonsterView>() == view;
        }

        /// <summary>Tells every tank within earshot about a noise.</summary>
        public void MakeNoise(Vector2 point, float radius)
        {
            NoiseCount++;
            LastNoise = point;
            foreach (DefenceTank tank in _tanks)
            {
                if (tank.State != AlertState.Disabled && PerceptionMath.CanHear(tank.Position, point, radius))
                {
                    tank.Hear(point);
                }
            }
        }

        void OnSimEvent(SimEvent simEvent)
        {
            if (_deployed && _mirroring)
            {
                MirrorEvent(in simEvent);
                return;
            }

            if (!_deployed || _simulation == null || _simulation.Phase != MatchPhase.Fighting)
            {
                return;
            }

            if (simEvent.Kind == SimEventKind.ShotFired || simEvent.Kind == SimEventKind.TankGrabbed || simEvent.Kind == SimEventKind.TankBroken)
            {
                ShowHandEvent(in simEvent);
                return;
            }

            switch (simEvent.Kind)
            {
                case SimEventKind.ThrowLanded:
                {
                    var size = (BuildingSize)simEvent.Size;
                    float blast = Game.SpecOf(size).BlastRadius;
                    MakeNoise(simEvent.A, Config.ImpactNoise(size));
                    AddRubble(simEvent.A, blast * Config.RubbleRadiusFactor);
                    foreach (DefenceTank tank in _tanks)
                    {
                        if (tank.State != AlertState.Disabled && (tank.Position - simEvent.A).magnitude <= blast)
                        {
                            KnockOut(tank, tank.Position - simEvent.A, simEvent.Monster);
                        }
                    }

                    break;
                }

                case SimEventKind.Landed:
                    if (simEvent.Value >= LoudLandingSpeed)
                    {
                        MakeNoise(simEvent.A, Config.LandingNoise);
                    }

                    break;

                case SimEventKind.Dashed:
                    MakeNoise(simEvent.A, Config.DashNoise);
                    break;

                case SimEventKind.Slapped:
                    MakeNoise(simEvent.A, Config.SlapNoise);
                    break;

                case SimEventKind.BuildingBroken:
                    MakeNoise(simEvent.A, Config.CrumbleNoise);
                    break;
            }
        }

        // ---- group plan

        /// <summary>
        /// For each monster that some tank has in sight: radio its position to the tanks in range, then
        /// hand out the jobs in the config, each to the nearest free tank.
        /// </summary>
        void Plan(MonsterState[] monsters)
        {
            for (int slot = 0; slot < monsters.Length; slot++)
            {
                DefenceTank spotter = null;
                bool seen = false;
                foreach (DefenceTank tank in _tanks)
                {
                    if (tank.State == AlertState.Alert && tank.TargetSlot == slot)
                    {
                        spotter ??= tank;
                        seen |= tank.SeesTarget;
                    }
                }

                if (spotter == null)
                {
                    continue;
                }

                Vector2 target = seen ? monsters[slot].Position : spotter.LastKnown;
                foreach (DefenceTank tank in _tanks)
                {
                    if (tank != spotter && (tank.Position - spotter.Position).magnitude <= Config.RadioRange)
                    {
                        tank.ReceiveReport(slot, target);
                    }
                }

                int count = 0;
                foreach (DefenceTank tank in _tanks)
                {
                    if (tank.TargetSlot == slot && (tank.State == AlertState.Alert || tank.Converging) && count < _members.Length)
                    {
                        _members[count] = tank;
                        _memberPositions[count] = tank.Position;
                        count++;
                    }
                }

                Vector2 front = spotter.Position - target;
                int roles = Mathf.Min(count, Config.Roles.Length);
                for (int i = 0; i < roles; i++)
                {
                    _slotPositions[i] = SquadTactics.SlotPosition(target, front, in Config.Roles[i]);
                }

                SquadTactics.Assign(_memberPositions, count, _slotPositions, roles, _assignment);
                int overflow = 0;
                for (int i = 0; i < count; i++)
                {
                    int role = _assignment[i];
                    Vector2 stand;
                    if (role >= 0)
                    {
                        stand = _slotPositions[role];
                    }
                    else
                    {
                        // More tanks than jobs: the rest join the last job, fanned out beside it.
                        role = Config.Roles.Length - 1;
                        SquadRole extra = Config.Roles[role];
                        extra.AngleDegrees += OverflowAngleStep * ++overflow;
                        stand = SquadTactics.SlotPosition(target, front, in extra);
                    }

                    Vector3 reachable = OnNavMesh(stand);
                    _members[i].RoleIndex = role;
                    _members[i].SlotPosition = new Vector2(reachable.x, reachable.z);
                }
            }
        }

        // ---- combat

        void Fire(DefenceTank tank, Vector2 target)
        {
            // It stops at the first standing building in its way and bursts there (story 101).
            Vector3 muzzle = tank.Muzzle.position;
            FlightPath open = FlightPath.Open(new Vector2(muzzle.x, muzzle.z), target, muzzle.y, ShellGround, Config.ShellArcHeight, Config.ShellSeconds);
            FlightPath path = _simulation.StopAtBuildings(in open, Game.ShotBlockPadding);
            Shell shell = SpawnShell(muzzle, path.End, path.Duration, Config.ShellDamage * tank.DamageFactor, path.ArcHeight, true);
            if (shell != null)
            {
                shell.Blocker = path.Blocker;
                ShellsFired++;
                ShowFire(tank);

                // The clients fly the same shell from this (story 073).
                ReportShot(tank, in path);
            }
        }

        /// <summary>A tank firing, as drawn (story 095 step 2): its own kick and flash, and smoke from the muzzle.</summary>
        void ShowFire(DefenceTank tank)
        {
            tank.PlayFire();
            Particles.Smoke(tank.Muzzle.position + tank.Muzzle.forward, 5, 1.3f);
            Particles.Dust(tank.transform.position, 4, 1.1f);
        }

        /// <summary>
        /// What a tank in a monster's hands does, seen on every machine (story 074): its shot flies from its
        /// muzzle (the rules judge where it hurts), and its pull-up and its breaking raise dust and sound.
        /// </summary>
        void ShowHandEvent(in SimEvent simEvent)
        {
            var at = new Vector3(simEvent.A.x, 0f, simEvent.A.y);
            switch (simEvent.Kind)
            {
                case SimEventKind.ShotFired:
                {
                    Vector3 from = simEvent.Building >= 0 && simEvent.Building < _tanks.Count
                        ? _tanks[simEvent.Building].Muzzle.position
                        : new Vector3(simEvent.A.x, simEvent.Value2, simEvent.A.y);

                    // To where the rules have it end: on the road, or against a building in its way (story 101).
                    var to = new Vector3(simEvent.B.x, Mathf.Max(ShellGround, simEvent.Value4), simEvent.B.y);
                    if (SpawnShell(from, to, simEvent.Value, 0f, simEvent.Value3, false) != null)
                    {
                        MonsterShots++;
                    }

                    if (simEvent.Building >= 0 && simEvent.Building < _tanks.Count)
                    {
                        ShowFire(_tanks[simEvent.Building]);
                    }

                    break;
                }

                case SimEventKind.TankGrabbed:
                    Particles.Dust(at, 8, 1.2f);
                    Audio.PlayAt(AudioDirector.Cue.Lift, at);
                    break;

                case SimEventKind.TankBroken:
                    // Broken in hand, it goes at once in the wreck's puff (story 099).
                    Particles.Dust(at + Vector3.up, 12, 1.5f);
                    Particles.Poof(at + (Vector3.up * 3f), 1f);
                    Audio.PlayAt(AudioDirector.Cue.Crumble, at);
                    break;
            }
        }

        /// <summary>How many shots from tanks in hand this machine has drawn. For tests.</summary>
        public int MonsterShots { get; private set; }

        /// <summary>
        /// Starts a pooled shell on its arc, or none when all are in the air. It ends at <paramref name="to"/>: on the
        /// road, or up a building in its way (story 101).
        /// </summary>
        Shell SpawnShell(Vector3 from, Vector3 to, float seconds, float damage, float arc, bool hurts)
        {
            foreach (Shell shell in _shells)
            {
                if (shell.Active)
                {
                    continue;
                }

                shell.Active = true;
                shell.From = from;
                shell.To = to;
                shell.Blocker = -1;
                shell.Elapsed = 0f;
                shell.Seconds = Mathf.Max(seconds, 0.05f);
                shell.Arc = arc;
                shell.Damage = damage;
                shell.Hurts = hurts;
                shell.Body.position = shell.From;
                shell.Body.rotation = AlongArc(shell, 0f);
                shell.Body.gameObject.SetActive(true);
                // The landing spot is marked on the road for the whole flight, so the monster can step away.
                shell.Marker.position = new Vector3(to.x, ShellGround, to.z);
                shell.Marker.localScale = new Vector3(Config.ShellRadius, 1f, Config.ShellRadius);
                shell.Marker.gameObject.SetActive(true);
                Particles.Dust(shell.From, 4, 0.7f);
                Audio.PlayAt(AudioDirector.Cue.TankFire, shell.From);
                return shell;
            }

            return null;
        }

        /// <summary>How high over the road a shell's landing ring lies.</summary>
        const float ShellGround = 0.15f;

        /// <summary>How far behind a shell's middle its smoke is left: its back (story 104).</summary>
        const float ShellTrailBack = 0.6f;

        /// <summary>How far either side of a point of the arc its direction is measured, as a part of the flight.</summary>
        const float ArcSlopeStep = 0.02f;

        /// <summary>Which way a shell points at this part of its flight: along its arc, nose first (story 104).</summary>
        static Quaternion AlongArc(Shell shell, float progress)
        {
            Vector3 along = ArcDirection(shell, progress);
            return along.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(along) : shell.Body.rotation;
        }

        static Vector3 ArcDirection(Shell shell, float progress)
        {
            Vector3 behind = ThrowArc.Evaluate(shell.From, shell.To, shell.Arc, Mathf.Max(progress - ArcSlopeStep, 0f));
            Vector3 ahead = ThrowArc.Evaluate(shell.From, shell.To, shell.Arc, Mathf.Min(progress + ArcSlopeStep, 1f));
            return ahead - behind;
        }

        /// <summary>
        /// The first shell in flight: where its nose points and which way its arc runs there. False when none flies.
        /// For tests (story 104).
        /// </summary>
        public bool FlyingShell(out Vector3 position, out Vector3 nose, out Vector3 along)
        {
            foreach (Shell shell in _shells)
            {
                if (shell.Active)
                {
                    position = shell.Body.position;
                    nose = shell.Body.forward;
                    along = ArcDirection(shell, Mathf.Clamp01(shell.Elapsed / shell.Seconds)).normalized;
                    return true;
                }
            }

            position = nose = along = Vector3.zero;
            return false;
        }

        void StepShells(float deltaTime, MonsterState[] monsters)
        {
            foreach (Shell shell in _shells)
            {
                if (!shell.Active)
                {
                    continue;
                }

                shell.Elapsed += deltaTime;
                float progress = Mathf.Clamp01(shell.Elapsed / shell.Seconds);
                shell.Body.position = ThrowArc.Evaluate(shell.From, shell.To, shell.Arc, progress);
                if (progress < 1f)
                {
                    shell.Body.rotation = AlongArc(shell, progress);
                    Particles.ShellTrail(shell.Body.position - (shell.Body.forward * ShellTrailBack), deltaTime);
                    continue;
                }

                shell.Active = false;
                shell.Body.gameObject.SetActive(false);
                shell.Marker.gameObject.SetActive(false);
                Particles.Dust(shell.To, 9, 1.3f);
                Particles.Smoke(shell.To + Vector3.up, 3, 1f);
                Audio.PlayAt(AudioDirector.Cue.ShellHit, shell.To);

                // A client's shell is only seen: the host's lands at the same moment and judges the hit. A
                // monster's shot is judged by the rules (story 074).
                if (monsters == null || !shell.Hurts)
                {
                    continue;
                }

                // A small building it ran into breaks (story 101); a bigger one or a tower stands.
                var point = new Vector2(shell.To.x, shell.To.z);
                if (shell.Blocker >= 0)
                {
                    _simulation.BreakByShell(shell.Blocker);
                }

                for (int slot = 0; slot < monsters.Length; slot++)
                {
                    MonsterState monster = monsters[slot];
                    bool inside = (monster.Position - point).magnitude <= Config.ShellRadius + (Game.MonsterRadius * 0.5f);
                    if (inside && monster.Height < Game.BlastDodgeHeight && _simulation.ApplyHazardHit(slot, shell.Damage, point))
                    {
                        ShellsHit++;
                    }
                }
            }
        }

        void Flatten(MonsterState[] monsters)
        {
            float reach = Game.MonsterRadius + Config.SquashExtraRadius;
            foreach (DefenceTank tank in _tanks)
            {
                if (tank.State == AlertState.Disabled)
                {
                    continue;
                }

                for (int slot = 0; slot < monsters.Length; slot++)
                {
                    MonsterState monster = monsters[slot];
                    Vector2 away = tank.Position - monster.Position;
                    if (monster.Health > 0f && monster.Height <= Config.SquashMaxMonsterHeight && away.magnitude <= reach)
                    {
                        KnockOut(tank, away, slot);
                        break;
                    }
                }
            }
        }

        void KnockOut(DefenceTank tank, Vector2 away, int bySlot)
        {
            Vector2 direction = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
            Vector3 position = tank.transform.position;
            tank.Knock(new Vector3(direction.x * Config.KnockSpeed * 0.6f, Config.KnockSpeed, direction.y * Config.KnockSpeed * 0.6f));
            Particles.Dust(position, 10, 1.4f);
            Audio.PlayAt(AudioDirector.Cue.CarKick, position);
            Report(SimEventKind.TankFlattened, tank, bySlot, position, tank.Position);
            if (bySlot >= 0 && bySlot < Flattened.Length)
            {
                Flattened[bySlot]++;
                TankFlattened?.Invoke(bySlot);
            }
        }

        // ---- rubble: a moving obstacle for the NavMesh

        /// <summary>Leaves a pile on the ground that tanks must drive around until it is cleared.</summary>
        public void AddRubble(Vector2 point, float radius)
        {
            Rubble pile = null;
            foreach (Rubble candidate in _rubble)
            {
                if (candidate.Timer <= 0f)
                {
                    pile = candidate;
                    break;
                }
            }

            if (pile == null && _rubble.Count < Config.MaxRubble)
            {
                var root = new GameObject("Rubble") { layer = IgnoreRaycastLayer };
                root.transform.SetParent(transform, false);
                Instantiate(RubblePrefab, root.transform);
                var obstacle = root.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Capsule;
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
                obstacle.height = 3f;
                pile = new Rubble { Root = root, Obstacle = obstacle };
                _rubble.Add(pile);
            }

            if (pile == null)
            {
                // Every pile is in use: move the one that has been lying longest.
                pile = _rubble[0];
                foreach (Rubble candidate in _rubble)
                {
                    if (candidate.Timer < pile.Timer)
                    {
                        pile = candidate;
                    }
                }
            }
            else
            {
                ActiveRubble++;
            }

            pile.Timer = Config.RubbleSeconds;
            pile.Root.transform.position = new Vector3(point.x, 0f, point.y);
            pile.Root.transform.rotation = Quaternion.Euler(0f, point.x * 37f, 0f);
            pile.Root.transform.localScale = new Vector3(radius, radius, radius);
            pile.Obstacle.radius = 1f;
            pile.Root.SetActive(true);
        }

        void StepRubble(float deltaTime)
        {
            foreach (Rubble pile in _rubble)
            {
                if (pile.Timer <= 0f)
                {
                    continue;
                }

                pile.Timer -= deltaTime;
                if (pile.Timer <= 0f)
                {
                    pile.Root.SetActive(false);
                    ActiveRubble--;
                }
            }
        }

        // ---- debugging aids

        void OnTankStateChanged(DefenceTank tank, AlertState from, AlertState to, string reason)
        {
            if (_log.Count == LogCapacity)
            {
                _log.RemoveAt(0);
            }

            string line = Time.time.ToString("F1") + " tank " + tank.Id + " " + from + "->" + to + ": " + reason;
            _log.Add(line);
            if (DebugView)
            {
                Debug.Log("[Defence] " + line);
            }

            if (to == AlertState.Alert && tank.TargetSlot == Flow.View.LocalSlot)
            {
                Audio.PlayAt(AudioDirector.Cue.TankAlert, tank.transform.position);
            }

            // The player it is after hears it on their own machine too (story 073).
            if (to == AlertState.Alert)
            {
                Report(SimEventKind.TankAlert, tank, tank.TargetSlot, tank.transform.position, tank.Position);
            }
        }

        void FaceIconsToCamera()
        {
            float yaw = Flow.View.MainCamera.transform.eulerAngles.y;
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            foreach (DefenceTank tank in _tanks)
            {
                tank.IconAlert.transform.rotation = facing;
                tank.IconQuestion.transform.rotation = facing;
            }
        }

        void UpdateDebugLines()
        {
            bool show = DebugView && _deployed;
            while (show && _coneLines.Count < _tanks.Count)
            {
                _coneLines.Add(CreateLine("Debug_Cone_" + _coneLines.Count));
                _pathLines.Add(CreateLine("Debug_Path_" + _pathLines.Count));
            }

            for (int i = 0; i < _coneLines.Count; i++)
            {
                DefenceTank tank = _tanks[i];
                bool visible = show && tank.State != AlertState.Disabled;
                _coneLines[i].enabled = visible;
                _pathLines[i].enabled = visible && tank.Agent.enabled && tank.Agent.hasPath;
                if (!visible)
                {
                    continue;
                }

                Color color = tank.State == AlertState.Alert ? AlertColor
                    : tank.State == AlertState.Suspicious ? SuspiciousColor
                    : tank.State == AlertState.Search ? SearchColor
                    : PatrolColor;
                DrawCone(_coneLines[i], tank, color);
                if (_pathLines[i].enabled)
                {
                    Vector3[] corners = tank.Agent.path.corners;
                    _pathLines[i].positionCount = corners.Length;
                    for (int corner = 0; corner < corners.Length; corner++)
                    {
                        _pathLines[i].SetPosition(corner, corners[corner] + (Vector3.up * 0.5f));
                    }

                    SetColor(_pathLines[i], color);
                }
            }
        }

        void DrawCone(LineRenderer line, DefenceTank tank, Color color)
        {
            Vector3 eye = tank.transform.position + (Vector3.up * 0.6f);
            float range = Config.ViewRange * tank.SightFactor;
            float heading = Mathf.Atan2(tank.LookDirection.x, tank.LookDirection.y) * Mathf.Rad2Deg;
            _conePoints[0] = eye;
            for (int i = 0; i <= ConeSegments; i++)
            {
                float angle = (heading - (Config.ViewAngleDegrees * 0.5f) + (Config.ViewAngleDegrees * i / ConeSegments)) * Mathf.Deg2Rad;
                _conePoints[i + 1] = eye + (new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * range);
            }

            _conePoints[ConeSegments + 2] = eye;
            line.positionCount = _conePoints.Length;
            line.SetPositions(_conePoints);
            SetColor(line, color);
        }

        void SetColor(Renderer target, Color color)
        {
            _block.SetColor(ColorId, color);
            target.SetPropertyBlock(_block);
        }

        LineRenderer CreateLine(string lineName)
        {
            var lineObject = new GameObject(lineName) { layer = IgnoreRaycastLayer };
            lineObject.transform.SetParent(transform, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.sharedMaterial = LineMaterial;
            line.useWorldSpace = true;
            line.widthMultiplier = 0.45f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }
    }
}
