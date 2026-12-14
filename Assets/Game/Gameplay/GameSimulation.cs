using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// The authoritative game rules (design/game-brief.md MVP features 1 to 3). Runs only on the host,
    /// has no scene or network dependency, and reports what happened through <see cref="Events"/>.
    /// This file holds the state, the match and the step; each kind of rule is in its own part
    /// (GameSimulation.Movement.cs, .Actions, .Throws, .Weapons, .GroundItems, .Wheel, .Sea, .Hits, .Buildings, .Course).
    /// </summary>
    public sealed partial class GameSimulation
    {
        /// <summary>Monsters in a duel; the training ground and a two-player game have this many.</summary>
        public const int MonsterCount = 2;

        /// <summary>The most monsters one game holds (2026-11-28 improvements, phase 4: three and four players).</summary>
        public const int MaxPlayers = 4;

        /// <summary>The most defence tanks a game's state carries (story 073).</summary>
        public const int MaxTanks = 8;

        const float MoatEdge = 0.05f;

        readonly GameConfig _config;
        readonly List<SimEvent> _events = new List<SimEvent>(32);
        readonly List<ThrowState> _throws = new List<ThrowState>(8);
        readonly TankState[] _tanks = new TankState[MaxTanks];
        readonly List<ShotState> _shots = new List<ShotState>(8);
        readonly List<GroundItem> _groundItems = new List<GroundItem>(8);

        ushort _nextItemId = 1;
        float _itemTimer;
        readonly System.Func<int, TankState> _tankAt;
        readonly System.Func<int, bool> _tankTaken;
        ushort _nextShotId = 1;
        readonly BuildingPlacement[] _layout;
        readonly StaticBlocker[] _blockers;
        readonly System.Func<int, bool> _isStanding;
        readonly System.Func<int, bool> _canGrab;

        // The same, for a raging monster: a tower too (story 089).
        readonly System.Func<int, bool> _canGrabRaging;
        readonly System.Random _spawnRandom;

        // The rising sea's circles for this round (story 084): index 0 the dry arena before any stage, then one
        // per stage. Their own random numbers, so the spawns and the things on the ground stay as they were.
        readonly System.Random _seaRandom;
        Vector2[] _seaCenters = new Vector2[1];
        float[] _seaRadii = new float[1];

        // What the sea has taken from each monster since its last note, and for how long (story 123).
        float[] _seaHurt = System.Array.Empty<float>();
        float[] _seaHurtSeconds = System.Array.Empty<float>();
        readonly MonsterInput[] _pairInputs;
        readonly float[] _healthScratch;
        readonly Vector2[] _spawns;
        ushort _nextThrowId = 1;

        /// <param name="playerCount">How many monsters fight: 2 to <see cref="MaxPlayers"/>, every one against every other.</param>
        public GameSimulation(GameConfig config, int spawnSeed = 12345, int playerCount = MonsterCount)
        {
            int count = Mathf.Clamp(playerCount, MonsterCount, MaxPlayers);
            _pairInputs = new MonsterInput[count];
            _healthScratch = new float[count];
            _spawns = new Vector2[count];
            _config = config;
            _spawnRandom = new System.Random(spawnSeed);
            _seaRandom = new System.Random(spawnSeed ^ 0x5EA5);
            _layout = config.BuildLayout();
            _blockers = config.BuildSolidBlockers();
            _isStanding = index => Buildings[index].Phase == BuildingPhase.Standing;
            // A building another monster has begun to pull up is theirs (story 096).
            _canGrab = index => Buildings[index].Phase == BuildingPhase.Standing && GrabTargeting.CanLift(Buildings[index].Size, false) && !BuildingPulledByAnother(index, -1);
            _canGrabRaging = index => Buildings[index].Phase == BuildingPhase.Standing && !BuildingPulledByAnother(index, -1);
            _tankAt = Tank;
            _tankTaken = TankTaken;
            Buildings = new BuildingState[_layout.Length];
            for (int i = 0; i < _layout.Length; i++)
            {
                Buildings[i] = new BuildingState { Index = i, Position = _layout[i].Position, Size = _layout[i].Size };
            }

            DeviceSpec[] devices = config.BuildDevices();
            Devices = new DeviceState[devices.Length];
            for (int i = 0; i < devices.Length; i++)
            {
                Devices[i] = new DeviceState { Index = i, Spec = devices[i] };
            }

            Monsters = new MonsterState[count];
            for (int slot = 0; slot < count; slot++)
            {
                Monsters[slot] = new MonsterState { Slot = slot };
            }

            ResetWorld();
        }

        public MonsterState[] Monsters { get; }
        public BuildingState[] Buildings { get; }

        /// <summary>How many monsters this game holds.</summary>
        public int PlayerCount => Monsters.Length;

        /// <summary>The course's devices; empty in a normal match.</summary>
        public DeviceState[] Devices { get; }
        public IReadOnlyList<ThrowState> Throws => _throws;

        /// <summary>The things lying on the ground to be picked up (story 075).</summary>
        public IReadOnlyList<GroundItem> GroundItems => _groundItems;

        /// <summary>The Ferris wheel (story 078).</summary>
        public WheelState Wheel { get; } = new WheelState();

        /// <summary>The rising sea, the world border (story 084).</summary>
        public SeaState Sea { get; } = new SeaState();

        /// <summary>Test hook (and the scenarios'): moves the clock of a timed fight to this many seconds left.</summary>
        public void SetSecondsLeft(float seconds)
        {
            if (Phase == MatchPhase.Fighting && !_config.Endless)
            {
                PhaseTimer = Mathf.Max(0.01f, seconds);
            }
        }

        /// <summary>The shells fired from tanks in hand that are in the air (story 074).</summary>
        public IReadOnlyList<ShotState> Shots => _shots;

        /// <summary>How many defence tanks the host's force has written into this state (story 073); none until it does.</summary>
        public int TankCount { get; private set; }

        /// <summary>One tank's pose, as the host's force last wrote it.</summary>
        public TankState Tank(int index)
        {
            return _tanks[index];
        }

        /// <summary>Says how many tanks there are; the host's defence force calls it as it deploys.</summary>
        public void SetTankCount(int count)
        {
            TankCount = Mathf.Clamp(count, 0, MaxTanks);
        }

        /// <summary>Writes one tank's pose, for the state the host sends.</summary>
        public void SetTank(int index, in TankState state)
        {
            if (index >= 0 && index < TankCount)
            {
                _tanks[index] = state;
            }
        }

        /// <summary>
        /// A tank fired a shell; clients fly it from this. Where it hurts is judged by the host alone (<see cref="ApplyHazardHit"/>).
        /// The path is as it really flies: cut short at a building in its way (story 101).
        /// </summary>
        public void RaiseTankFired(int tank, in FlightPath path)
        {
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.TankFired,
                Other = -1,
                Building = (short)tank,
                A = path.Origin,
                B = path.Target,
                Value = path.Duration,
                Value2 = path.OriginHeight,
                Value3 = path.ArcHeight,
                Value4 = path.EndHeight
            });
        }

        /// <summary>A tank caught sight of a monster: that monster's player hears the alarm.</summary>
        public void RaiseTankAlert(int tank, int targetSlot, Vector2 at)
        {
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.TankAlert,
                Monster = (sbyte)Mathf.Max(0, targetSlot),
                Other = (sbyte)targetSlot,
                Building = (short)tank,
                A = at
            });
        }

        /// <summary>A tank was knocked flying, by a monster stepping on it or a building's blast (bySlot -1 for none).</summary>
        public void RaiseTankFlattened(int tank, int bySlot, Vector2 at)
        {
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.TankFlattened,
                Monster = (sbyte)Mathf.Max(0, bySlot),
                Other = (sbyte)bySlot,
                Building = (short)tank,
                A = at
            });
        }
        public IReadOnlyList<SimEvent> Events => _events;
        public MatchPhase Phase { get; private set; } = MatchPhase.Waiting;
        public float PhaseTimer { get; private set; }
        public int Winner { get; private set; } = MatchRules.Undecided;
        public GameConfig Config => _config;

        /// <summary>Forget the events reported so far; call after consuming them.</summary>
        public void ClearEvents()
        {
            _events.Clear();
        }

        /// <summary>
        /// Starts a match from Waiting, or a rematch from Finished, resetting the whole world.
        /// With <paramref name="introducesMap"/>, a match's first round (the one begun from Waiting) counts the map's
        /// introduction before its countdown (story 126); a next round or a rematch never does.
        /// </summary>
        /// <returns>False when the transition table forbids starting from the current phase.</returns>
        public bool BeginMatch(bool introducesMap = false)
        {
            MatchPhase from = Phase;
            if (!TrySetPhase(MatchPhase.Countdown))
            {
                return false;
            }

            NextRoundDue = false;
            ResetWorld();
            PhaseTimer = _config.CountdownSeconds + MapIntro.SecondsBefore(from, introducesMap, _config, Wheel.Phase != WheelPhase.Gone);
            return true;
        }

        /// <summary>How much of the map's introduction is left before the count, in seconds (story 126); 0 once the count runs.</summary>
        public float IntroLeft => MapIntro.Left(Phase, PhaseTimer, _config);

        /// <summary>Ends the map's introduction at once, leaving the whole countdown (story 126: a game alone skips it).</summary>
        /// <returns>False when no introduction was running.</returns>
        public bool SkipIntro()
        {
            if (IntroLeft <= 0f)
            {
                return false;
            }

            PhaseTimer = _config.CountdownSeconds;
            return true;
        }

        /// <summary>
        /// True while a finished round is counting down to the next round of its set. The count is
        /// <see cref="PhaseTimer"/>; at zero the next round's countdown begins. Story 039.
        /// </summary>
        public bool NextRoundScheduled => Phase == MatchPhase.Finished && PhaseTimer > 0f;

        /// <summary>
        /// Set by whoever begins rounds itself (story 118: a session has every player load the map first). The wait
        /// before the next round of a set then ends in <see cref="NextRoundDue"/>, not in the countdown, and the
        /// round begins when <see cref="BeginMatch"/> is called. Off, the next round begins by itself.
        /// </summary>
        public bool HoldsNextRound { get; set; }

        /// <summary>
        /// True once the wait before a held next round has run out, until the round is begun or called off. The
        /// result stays up meanwhile and the count stays at its last moment: <see cref="NextRoundScheduled"/> is
        /// still true.
        /// </summary>
        public bool NextRoundDue { get; private set; }

        /// <summary>What is left of the count while a held next round waits to be begun: its last moment.</summary>
        const float HeldRoundTimer = 0.001f;

        /// <summary>The wait before the next round is over: it begins, or, held, says it is due.</summary>
        bool NextRoundComes()
        {
            if (!HoldsNextRound)
            {
                return BeginMatch();
            }

            PhaseTimer = HeldRoundTimer;
            NextRoundDue = true;
            return true;
        }

        /// <summary>
        /// From Finished only: begins the next round by itself after <paramref name="seconds"/>.
        /// With no time given it begins at once.
        /// </summary>
        /// <returns>False outside Finished, where there is no round to follow.</returns>
        public bool ScheduleNextRound(float seconds)
        {
            if (Phase != MatchPhase.Finished)
            {
                return false;
            }

            if (seconds > 0f)
            {
                PhaseTimer = seconds;
                return true;
            }

            return NextRoundComes();
        }

        /// <summary>Forgets a scheduled next round; the finished round then waits for a rematch.</summary>
        public void CancelNextRound()
        {
            if (Phase == MatchPhase.Finished)
            {
                PhaseTimer = 0f;
                NextRoundDue = false;
            }
        }

        /// <summary>Requests a phase change, refusing anything outside the transition table.</summary>
        public bool TrySetPhase(MatchPhase next)
        {
            if (!MatchRules.CanTransition(Phase, next))
            {
                return false;
            }

            Phase = next;
            _events.Add(new SimEvent { Kind = SimEventKind.PhaseChanged, Value = (float)next });
            return true;
        }

        /// <summary>Advances a game of two by one step; any further monsters stand still.</summary>
        public void Tick(float deltaTime, in MonsterInput input0, in MonsterInput input1)
        {
            System.Array.Clear(_pairInputs, 0, _pairInputs.Length);
            _pairInputs[0] = input0;
            _pairInputs[1] = input1;
            Tick(deltaTime, _pairInputs);
        }

        /// <summary>A monster that is down: beaten in a game of more than two, it lies out of the rest of the round.</summary>
        static bool IsDown(MonsterState monster)
        {
            return monster.Health <= 0f;
        }

        /// <summary>
        /// The standing monster other than <paramref name="slot"/> nearest a point, or -1 when none is
        /// left. With two monsters, simply the other one.
        /// </summary>
        public int NearestFoe(int slot, Vector2 point)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int other = 0; other < Monsters.Length; other++)
            {
                if (other == slot || IsDown(Monsters[other]))
                {
                    continue;
                }

                float distance = (Monsters[other].Position - point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = other;
                }
            }

            return best;
        }

        /// <summary>Advances the world by one step; <paramref name="inputs"/> holds one input for each monster.</summary>
        public void Tick(float deltaTime, MonsterInput[] inputs)
        {
            switch (Phase)
            {
                case MatchPhase.Countdown:
                    PhaseTimer -= deltaTime;
                    if (PhaseTimer <= 0f && TrySetPhase(MatchPhase.Fighting))
                    {
                        PhaseTimer = _config.MatchSeconds;
                    }

                    break;

                case MatchPhase.Fighting:
                    if (!_config.Endless)
                    {
                        PhaseTimer -= deltaTime;
                    }

                    MovePlatforms(deltaTime);
                    for (int slot = 0; slot < Monsters.Length; slot++)
                    {
                        if (IsDown(Monsters[slot]))
                        {
                            // Out of the round: it only comes down to the ground.
                            StepHeight(Monsters[slot], false, deltaTime);
                            continue;
                        }

                        StepMonster(Monsters[slot], in inputs[slot], deltaTime);
                    }

                    ResolveCollisions();
                    StepThrows(deltaTime);
                    StepShots(deltaTime);
                    StepGroundItems(deltaTime);
                    StepBuildings(deltaTime);
                    StepWheel(deltaTime);
                    StepSea(deltaTime);
                    StepRage(deltaTime);
                    StepDevices(deltaTime);
                    if (_config.TrainingDummy)
                    {
                        // The practice opponent cannot be beaten: it recovers and never drops to zero.
                        MonsterState dummy = Monsters[1];
                        dummy.Health = Mathf.Clamp(dummy.Health + (_config.DummyRegenPerSecond * deltaTime), 1f, _config.MaxHealth);
                    }

                    for (int slot = 0; slot < Monsters.Length; slot++)
                    {
                        _healthScratch[slot] = Monsters[slot].Health;
                    }

                    if (MatchRules.TryResolve(_healthScratch, Monsters.Length, PhaseTimer <= 0f, out int winner)
                        && TrySetPhase(MatchPhase.Finished))
                    {
                        Winner = winner;
                        PhaseTimer = 0f;
                    }

                    break;

                case MatchPhase.Finished:
                    // Nobody is left hanging in the air when the match ends mid-jump.
                    foreach (MonsterState monster in Monsters)
                    {
                        StepHeight(monster, false, deltaTime);
                    }

                    if (PhaseTimer > 0f && !NextRoundDue)
                    {
                        PhaseTimer -= deltaTime;
                        if (PhaseTimer <= 0f)
                        {
                            NextRoundComes();
                        }
                    }

                    break;
            }
        }

        void ResetWorld()
        {
            ChooseSpawns(_spawns);
            Vector2 middle = Vector2.zero;
            foreach (Vector2 spawn in _spawns)
            {
                middle += spawn / _spawns.Length;
            }

            foreach (MonsterState monster in Monsters)
            {
                monster.Position = _spawns[monster.Slot];
                monster.Velocity = Vector2.zero;
                monster.Knockback = Vector2.zero;
                monster.DashDirection = Vector2.zero;

                // Two face each other; more face the middle of them all.
                Vector2 toward = Monsters.Length == MonsterCount ? _spawns[1 - monster.Slot] - _spawns[monster.Slot] : middle - _spawns[monster.Slot];
                monster.Facing = toward.sqrMagnitude > 0.0001f ? toward.normalized : Vector2.up;
                monster.Health = _config.StartHealth > 0f ? Mathf.Min(_config.StartHealth, _config.MaxHealth) : _config.MaxHealth;
                monster.Checkpoint = -1;
                System.Array.Clear(monster.Items, 0, monster.Items.Length);
                monster.Action = MonsterAction.Free;
                monster.ActionTimer = 0f;
                monster.HeldBuilding = MonsterState.NoBuilding;
                monster.GrabTarget = MonsterState.NoBuilding;
                monster.HeldTank = MonsterState.NoTank;
                monster.GrabTank = MonsterState.NoTank;
                monster.TankShots = 0;
                monster.ShotCooldown = 0f;
                monster.Pouch = MonsterState.NoItem;
                monster.Weapon = MonsterState.NoItem;
                monster.WeaponUses = 0;
                monster.HandSeconds = 0f;
                monster.Raging = false;
                monster.HasWheelTicket = false;
                monster.RidingWheel = false;
                monster.DashTimer = 0f;
                monster.DashCooldown = 0f;
                monster.SlapCooldown = 0f;
                monster.Height = 0f;
                monster.VerticalSpeed = 0f;
                monster.AirJumpsUsed = 0;
                monster.JumpBufferTimer = 0f;
                monster.JumpCut = false;
            }

            foreach (BuildingState building in Buildings)
            {
                building.Phase = BuildingPhase.Standing;
                building.RegrowTimer = 0f;
            }

            ResetWheel();
            PlanSea();

            foreach (DeviceState device in Devices)
            {
                device.Active = false;
                device.Open = 0f;
                device.Position = device.Spec.Position;
                device.Travel = 0f;
                device.Direction = 1;
                device.Pause = device.Spec.PauseSeconds;
            }

            _throws.Clear();
            _shots.Clear();
            _groundItems.Clear();
            _itemTimer = _config.GroundItemFirstSeconds;
            TankCount = 0;
            Winner = MatchRules.Undecided;
        }

        /// <summary>
        /// Where each monster starts. Two start between the least and most separation of each other;
        /// more start at least the least separation from every one before them, so no two begin side by side.
        /// </summary>
        void ChooseSpawns(Vector2[] spawns)
        {
            if (_config.Course != null && _config.Course.Spawns.Length >= spawns.Length)
            {
                for (int slot = 0; slot < spawns.Length; slot++)
                {
                    spawns[slot] = _config.Course.Spawns[slot];
                }

                return;
            }

            CityLayout city = _config.City;
            if (city == null)
            {
                // The two corners of a duel, and in a bigger game the other two corners, exactly.
                Vector2 first = _config.SpawnOf(0);
                Vector2[] corners = { first, -first, new Vector2(first.y, -first.x), new Vector2(-first.y, first.x) };
                for (int slot = 0; slot < spawns.Length; slot++)
                {
                    spawns[slot] = corners[slot];
                }

                return;
            }

            Vector2[] points = city.SpawnPoints;
            spawns[0] = points[_spawnRandom.Next(points.Length)];
            for (int slot = 1; slot < spawns.Length; slot++)
            {
                Vector2 best = -spawns[0];
                float bestNearest = -1f;
                for (int attempt = 0; attempt < 128; attempt++)
                {
                    Vector2 candidate = points[_spawnRandom.Next(points.Length)];
                    float nearest = float.MaxValue;
                    for (int other = 0; other < slot; other++)
                    {
                        nearest = Mathf.Min(nearest, (candidate - spawns[other]).magnitude);
                    }

                    bool inReach = (candidate - spawns[0]).magnitude <= _config.SpawnMaxSeparation;
                    if (nearest >= _config.SpawnMinSeparation && inReach)
                    {
                        best = candidate;
                        bestNearest = float.MaxValue;
                        break;
                    }

                    if (nearest > bestNearest)
                    {
                        bestNearest = nearest;
                        best = candidate;
                    }
                }

                spawns[slot] = best;
            }
        }
    }
}
