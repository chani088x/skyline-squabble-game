using System.Collections.Generic;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    public enum SessionMode : byte
    {
        Single = 0,
        Online = 1
    }

    /// <summary>
    /// The one networked object of a game. On the host it owns the room's roster and the simulation,
    /// feeds the simulation input from the local player and from the AI or the joined players, and
    /// publishes the result. On a client it forwards input, predicts its own monster and hands received
    /// state to the view.
    ///
    /// A room seats two to four players (2026-11-28 improvements, phase 4). An online room gathers in
    /// the lobby; once everyone seated is ready, and there are at least two, the host starts the game.
    /// A player who leaves during a game stops it for everyone; the host can take the room back to the
    /// lobby. Against the AI there is no lobby: the game starts at once with the AI in the other seats.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class NetSession : NetworkBehaviour
    {
        public const int HostSlot = 0;
        public const int RemoteSlot = 1;

        const float AimDistance = 400f;

        /// <summary>How fast the drawn height closes on the host's while the host alone decides it, as a share of what is left a second.</summary>
        const float HostHeightSharpness = 20f;

        /// <summary>
        /// How far, in metres, the height this machine foresaw may be from the host's before it stops foreseeing
        /// this flight and draws the host's height instead: a jump the host did not allow, or a fall it alone knows of.
        /// </summary>
        const float HeightTrustMetres = 2.5f;
        const float MaximumStepSeconds = 0.05f;
        const float MaximumFrameSeconds = 0.3f;

        public GameConfig Config;

        /// <summary>Set by the launcher before spawning.</summary>
        public SessionMode Mode { get; set; }

        /// <summary>Set by the launcher before spawning: how many play against the AI, the player included.</summary>
        public int SoloPlayers { get; set; } = GameSimulation.MonsterCount;

        /// <summary>Set by the launcher before spawning: the item rule for a game against the AI (phase 5).</summary>
        public bool SoloItemRule { get; set; }

        /// <summary>
        /// Host only: in a random match (story 088), how many players it waits for; the match begins by itself once
        /// they are all in, with no one to say ready. 0 in a room on the local network.
        /// </summary>
        public int QuickMatchPlayers { get; set; }

        /// <summary>True in a random match (story 088), on every machine: the roster says so.</summary>
        public bool QuickMatch => _roster.Value.QuickMatch;

        /// <summary>How many simulation steps the host has run, for diagnostics.</summary>
        public int SimulatedSteps { get; private set; }

        /// <summary>Host-only read access for tooling; null while the room gathers in the lobby.</summary>
        public GameSimulation Simulation { get; private set; }

        readonly NetworkVariable<Roster> _roster = new NetworkVariable<Roster>();
        readonly PredictionHistory _foreseen = new PredictionHistory();
        readonly Seat[] _seats = new Seat[NetProtocol.MaxPlayers];

        // Host only: each seat's place in the room its player came from (story 113); the match seats them in that order.
        readonly byte[] _places = new byte[NetProtocol.MaxPlayers];
        readonly MonsterInput[] _inputs = new MonsterInput[NetProtocol.MaxPlayers];
        readonly int[] _wins = new int[NetProtocol.MaxPlayers];

        /// <summary>What the host keeps for each seat: the input of the player in it, or the AI playing it.</summary>
        sealed class Seat
        {
            public InputPacket Input;
            public ushort Sequence;

            /// <summary>Seconds of the match played with <see cref="Input"/> in hand: sent back with each state (NetProtocol 27).</summary>
            public float AckAge;
            public byte ActionSeen;
            public byte DashSeen;
            public byte CancelSeen;
            public byte UseItemSeen;
            public byte JumpSeen;
            public byte BoardSeen;
            public byte SlapSeen;
            public AiBrain Ai;
            public readonly RateGate NameGate = new RateGate(RenameInterval);
            public readonly RateGate LookGate = new RateGate(RenameInterval);

            public void Clear()
            {
                Input = default;
                Sequence = 0;
                AckAge = 0f;
                ActionSeen = 0;
                DashSeen = 0;
                CancelSeen = 0;
                UseItemSeen = 0;
                JumpSeen = 0;
                BoardSeen = 0;
                SlapSeen = 0;
                Ai = null;

                // The seat is another player's now: one has joined or left, or the match has seated everyone in the
                // room's order (story 113). What the player before sent must not hold this one's name or look back:
                // the last to connect sends them after the match has moved it, and they were turned away when the
                // seat's player before had sent its own within the interval (2026-12-07, a guest shown by its
                // monster's name).
                NameGate.Reset();
                LookGate.Reset();
            }
        }

        GameFlow _flow;
        BuildingPlacement[] _layout;
        float _sendTimer;
        uint _snapshotSequence;
        ushort _inputSequence;
        byte _rematchVotes;
        byte _localActionCount;
        byte _localDashCount;
        byte _localCancelCount;
        byte _localUseItemCount;
        byte _localBoardCount;
        byte _localSlapCount;
        byte _localJumpCount;
        bool _predictionReady;
        Vector2 _predicted;
        Vector2 _predictedVelocity;
        Vector2 _dashDirection;
        float _dashTimer;
        int _localSlot = -1;

        // A client's own monster, foreseen (2026-12-06): what is still to correct, its jump, the way it faces and its slap.
        double _predictionClock;
        Vector2 _pendingError;
        float _pendingLift;
        MovementRules.JumpState _jump;
        bool _heightFromHost;
        Vector2 _facing;
        float _slapTimer;

        // A client's own dash, throw and shots, foreseen (story 117): shown at the press, on this machine's clock.
        readonly DashForecast _dash = new DashForecast();
        readonly ThrowForecast _throw = new ThrowForecast();
        float _shotTimer;
        System.Func<int, bool> _isStandingHere;

        /// <summary>How long ago the moment the host's newest state stands for was, in seconds: the round trip.</summary>
        float _leadSeconds;

        // A client's own pull, foreseen (story 117), and the world its target is chosen from: the newest state.
        readonly PullForecast _pull = new PullForecast();
        Snapshot _pullWorld;
        bool _pullRaging;
        System.Func<int, bool> _canPull;
        System.Func<int, TankState> _pullTankAt;
        System.Func<int, bool> _pullTankTaken;

        float SendInterval => 1f / NetProtocol.SendRateHz;

        float InputInterval => 1f / NetProtocol.InputRateHz;

        double _spawnTime;

        /// <summary>Seconds of real time since this session began here; on the host, the clock states are stamped with.</summary>
        float HostClock => (float)(Time.unscaledTimeAsDouble - _spawnTime);

        /// <summary>
        /// True when it is time to send again. The time left over is carried into the next turn, so
        /// sends keep an even rate whatever the frame rate. It used to start again from nothing at each
        /// send, which at 60 frames a second sent every second or third frame by turns, and the
        /// unevenness showed on the other screen as stutter.
        /// </summary>
        bool TakeSendTurn(float deltaTime, float interval)
        {
            _sendTimer += deltaTime;
            if (_sendTimer < interval)
            {
                return false;
            }

            _sendTimer = Mathf.Min(_sendTimer - interval, interval);
            return true;
        }

        /// <summary>The room as everyone sees it.</summary>
        public Roster Roster => _roster.Value;

        /// <summary>Where the room is: gathering, playing, or stopped.</summary>
        public SessionStage Stage => (SessionStage)Mathf.Min(_roster.Value.Stage, (byte)SessionStage.Halted);

        /// <summary>How many seats the room has.</summary>
        public int RoomSize => Mathf.Clamp(_roster.Value.RoomSize, GameSimulation.MonsterCount, NetProtocol.MaxPlayers);

        /// <summary>How many seats are taken.</summary>
        public int PresentCount => _roster.Value.PresentCount;

        /// <summary>The seat this machine plays, or -1 before the room has given it one.</summary>
        public int LocalSlot => _localSlot;

        /// <summary>
        /// True once an online game has lost a player: the world stops where it was, clock and all,
        /// instead of playing on with an empty seat whose last input keeps walking it.
        /// </summary>
        public bool Halted => Stage == SessionStage.Halted;

        /// <summary>The seat of the player whose leaving stopped the game, or -1.</summary>
        public int Leaver => Halted ? _roster.Value.Leaver : -1;

        public override void OnNetworkSpawn()
        {
            _spawnTime = Time.unscaledTimeAsDouble;
            _flow = FindAnyObjectByType<GameFlow>();
            _layout = Config.BuildLayout();
            for (int seat = 0; seat < _seats.Length; seat++)
            {
                _seats[seat] = new Seat();
                _places[seat] = seat == HostSlot ? (byte)0 : NetProtocol.NoPlace;
            }

            if (IsServer)
            {
                var roster = new Roster
                {
                    RoomSize = (byte)Mathf.Clamp(Mode == SessionMode.Single ? SoloPlayers : QuickMatchPlayers > 0 ? QuickMatchPlayers : _flow.Settings.RoomSize,
                        GameSimulation.MonsterCount, NetProtocol.MaxPlayers),
                    Rules = QuickMatchPlayers > 0 ? Roster.QuickMatchFlag : (byte)0,
                    Stage = (byte)SessionStage.Lobby,
                    Leaver = -1
                };
                roster.Set(HostSlot, new RosterEntry
                {
                    ClientId = NetworkManager.LocalClientId,
                    Name = new FixedString64Bytes(NetProtocol.SanitizeName(_flow.Settings.PlayerName)),
                    Look = _flow.Settings.PackedLook,
                    Flags = RosterEntry.PresentFlag
                });

                _localSlot = HostSlot;
                _flow.View.BeginSession(HostSlot, true);
                if (Mode == SessionMode.Single)
                {
                    // The AI takes every other seat; against the dummy of the training ground it stands still.
                    int players = Config.TrainingDummy ? GameSimulation.MonsterCount : roster.RoomSize;
                    roster.RoomSize = (byte)players;
                    roster.Rules = SoloItemRule && !Config.TrainingDummy ? Roster.ItemRuleFlag : (byte)0;
                    // The AI plays the other monster than the player's, then the next by turns; hats and dances by chance.
                    int playerMonster = NetProtocol.CharacterOf(_flow.Settings.PackedLook);
                    for (int seat = 1; seat < players; seat++)
                    {
                        int monster = (playerMonster + seat) % NetProtocol.LookCharacterCount;
                        roster.Set(seat, new RosterEntry
                        {
                            ClientId = NetworkManager.LocalClientId,
                            Look = NetProtocol.PackLook(0, Random.Range(0, NetProtocol.LookHatCount), Random.Range(0, NetProtocol.LookDanceCount), monster),
                            Flags = RosterEntry.PresentFlag | RosterEntry.ReadyFlag | RosterEntry.AiFlag
                        });
                    }

                    _roster.Value = roster;
                    StartMatch();
                }
                else
                {
                    _roster.Value = roster;
                }
            }
            else
            {
                // Only the host is told the mode when the session is made. Whoever joined one is, by
                // that fact, playing online: left at its default this said "single player" here, so a
                // joining player's rounds were judged as rounds against the AI (SEC-007).
                Mode = SessionMode.Online;
                SubmitNameRpc(new FixedString64Bytes(NetProtocol.SanitizeName(_flow.Settings.PlayerName)));
                SubmitLookRpc(_flow.Settings.PackedLook);
                FindLocalSeat();
            }

            _flow.OnSessionSpawned(this);
        }

        /// <summary>A client learns its seat from the roster, which the host fills in when it lets it in.</summary>
        void FindLocalSeat()
        {
            if (_localSlot >= 0)
            {
                return;
            }

            int seat = _roster.Value.SeatOf(NetworkManager.LocalClientId);
            if (seat >= 0)
            {
                _localSlot = seat;
                _flow.View.BeginSession(seat, false);
            }
        }

        /// <summary>
        /// A client's seat can move when the game starts and the seats are closed up; the drawing
        /// follows it, and the prediction starts again from the new seat's monster.
        /// </summary>
        void FollowLocalSeat()
        {
            if (_localSlot < 0)
            {
                FindLocalSeat();
                return;
            }

            int seat = _roster.Value.SeatOf(NetworkManager.LocalClientId);
            if (seat >= 0 && seat != _localSlot)
            {
                _localSlot = seat;
                _predictionReady = false;
                _flow.View.MoveLocalSlot(seat);
            }
        }

        /// <summary>How often a joining player may change name or look, in seconds (SEC-008).</summary>
        const float RenameIntervalSeconds = 1f;

#if AUTOTEST
        /// <summary>
        /// Test builds only: the interval in place of <see cref="RenameIntervalSeconds"/>, or 0 for the real one. Set
        /// before a session is made. A long one makes "the seat's player before me sent its name a moment ago"
        /// certain instead of a matter of timing.
        /// </summary>
        public static float RenameIntervalForTesting { get; set; }
#endif

        static float RenameInterval
        {
            get
            {
#if AUTOTEST
                if (RenameIntervalForTesting > 0f)
                {
                    return RenameIntervalForTesting;
                }
#endif
                return RenameIntervalSeconds;
            }
        }

        /// <summary>How many name and look changes from joining players the host turned away for coming too fast (SEC-008).</summary>
        public int RefusedFromClient
        {
            get
            {
                int refused = 0;
                foreach (Seat seat in _seats)
                {
                    refused += seat == null ? 0 : seat.NameGate.Refused + seat.LookGate.Refused;
                }

                return refused;
            }
        }

        /// <summary>Rounds a seat has won in the set being played.</summary>
        public int Wins(int slot)
        {
            return slot >= 0 && slot < NetProtocol.MaxPlayers ? _roster.Value.Get(slot).Wins : 0;
        }

        /// <summary>Rounds every seat has won, for the set rules. The array is reused.</summary>
        public int[] AllWins()
        {
            _roster.Value.CopyWins(_wins);
            return _wins;
        }

        /// <summary>How many monsters the game being played holds; the seats taken while gathering.</summary>
        public int PlayerCount => Simulation != null ? Simulation.PlayerCount
            : _flow != null && _flow.View.HasSnapshot ? Mathf.Clamp(_flow.View.Latest.Count, GameSimulation.MonsterCount, NetProtocol.MaxPlayers)
            : Mathf.Max(GameSimulation.MonsterCount, PresentCount);

        /// <summary>The name to show for a seat: the one the player entered, or else their monster's.</summary>
        public string DisplayName(int slot)
        {
            if (Config.TrainingDummy && slot == RemoteSlot)
            {
                return Strings.DummyName;
            }

            string entered = CleanName(slot);
            if (entered.Length > 0)
            {
                return entered;
            }

            // Nobody named: the monster's own name, with the seat's number when another seat would read the same.
            string monster = MonsterNameOf(slot);
            for (int other = 0; other < NetProtocol.MaxPlayers; other++)
            {
                if (other != slot && SeatEntry(other).Present && CleanName(other).Length == 0 && MonsterNameOf(other) == monster)
                {
                    // Made once per monster, not once per frame: the screens ask every frame.
                    if (_numberedOf[slot] != monster)
                    {
                        _numberedOf[slot] = monster;
                        _numbered[slot] = monster + " " + (slot + 1);
                    }

                    return _numbered[slot];
                }
            }

            return monster;
        }

        readonly string[] _numberedOf = new string[NetProtocol.MaxPlayers];
        readonly string[] _numbered = new string[NetProtocol.MaxPlayers];

        string MonsterNameOf(int slot)
        {
            return Strings.CharacterNames[NetProtocol.CharacterOf(SeatEntry(slot).Look)];
        }

        /// <summary>What the room says about a seat.</summary>
        public RosterEntry SeatEntry(int slot)
        {
            return slot >= 0 && slot < NetProtocol.MaxPlayers ? _roster.Value.Get(slot) : default;
        }

        readonly FixedString64Bytes[] _nameSeen = new FixedString64Bytes[NetProtocol.MaxPlayers];
        readonly string[] _nameClean = { string.Empty, string.Empty, string.Empty, string.Empty };

        /// <summary>
        /// A seat's name, cleaned here whoever sent it (SEC-004). The host cleans the names it is
        /// given, but a client has only the host's word for all of them; a host that sends something
        /// else must not get it onto this screen. Cleaned once per change, not once per frame.
        /// </summary>
        string CleanName(int slot)
        {
            if (slot < 0 || slot >= NetProtocol.MaxPlayers)
            {
                return string.Empty;
            }

            FixedString64Bytes sent = SeatEntry(slot).Name;
            if (!sent.Equals(_nameSeen[slot]))
            {
                _nameSeen[slot] = sent;
                _nameClean[slot] = NetProtocol.SanitizeName(sent.ToString());
            }

            return _nameClean[slot];
        }

        /// <summary>How many states and events from the host this client refused as malformed (SEC-002).</summary>
        public int RefusedFromHost { get; private set; }

        public override void OnNetworkDespawn()
        {
            if (_flow != null)
            {
                _flow.OnSessionDespawned(this);
            }
        }

        // ---- the room (host)

        /// <summary>
        /// Host only, from the connection approval: gives a joining machine a seat, noting its place in the room it came
        /// from (<see cref="NetProtocol.PlaceOf"/>) for when the game begins. Refused when the room is full, a game is
        /// being played, or the room is a game against the AI.
        /// </summary>
        public bool TryReserveSeat(ulong clientId, byte place)
        {
            if (!IsServer || Mode != SessionMode.Online || Stage != SessionStage.Lobby)
            {
                return false;
            }

            Roster roster = _roster.Value;
            int seat = roster.Seat(clientId, place, _places);
            if (seat < 0)
            {
                return false;
            }

            _seats[seat].Clear();
            _roster.Value = roster;
            return true;
        }

        /// <summary>Host only: a player has arrived. The seat was given when it was let in.</summary>
        public void OnRemoteJoined(ulong clientId)
        {
            int seat = _roster.Value.SeatOf(clientId);
            if (seat >= 0)
            {
                _seats[seat].Clear();
            }
        }

        /// <summary>
        /// Host only: a player has gone. In the lobby their seat is simply empty again. During a game
        /// the game stops for everyone, and a next round that was counting down is called off.
        /// </summary>
        public void OnRemoteLeft(ulong clientId)
        {
            if (!IsServer)
            {
                return;
            }

            Roster roster = _roster.Value;
            int seat = roster.SeatOf(clientId);
            if (seat < 0)
            {
                return;
            }

            if (Stage == SessionStage.Match)
            {
                Simulation?.CancelNextRound();
                roster.Stage = (byte)SessionStage.Halted;
                roster.Leaver = (sbyte)seat;
            }

            RosterEntry entry = roster.Get(seat);
            entry.Flags = 0;
            entry.ClientId = ulong.MaxValue;
            roster.Set(seat, entry);
            _seats[seat].Clear();
            _roster.Value = roster;
        }

        /// <summary>Host only: takes a stopped game, or a finished set, back to the lobby. Everyone must say ready again.</summary>
        public void ReturnToLobby()
        {
            if (!IsServer || Mode != SessionMode.Online)
            {
                return;
            }

            Roster roster = _roster.Value;
            roster.Stage = (byte)SessionStage.Lobby;
            roster.Leaver = -1;
            roster.CloseGate();
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = roster.Get(seat);
                if (!entry.Present)
                {
                    roster.Set(seat, default);
                    continue;
                }

                entry.Flags = (byte)(entry.Flags & ~RosterEntry.ReadyFlag);
                entry.Wins = 0;
                roster.Set(seat, entry);
            }

            Simulation = null;
            _rematchVotes = 0;
            _roster.Value = roster;
        }

        /// <summary>Says whether this machine's player is ready to start.</summary>
        public void SetReady(bool ready)
        {
            if (IsServer)
            {
                SetSeatReady(HostSlot, ready);
            }
            else
            {
                SetReadyRpc(ready);
            }
        }

        /// <summary>True when this machine's player has said they are ready.</summary>
        public bool LocalReady => _localSlot >= 0 && SeatEntry(_localSlot).Ready;

        void SetSeatReady(int seat, bool ready)
        {
            if (Stage != SessionStage.Lobby)
            {
                return;
            }

            Roster roster = _roster.Value;
            RosterEntry entry = roster.Get(seat);
            if (!entry.Present)
            {
                return;
            }

            entry.Flags = ready ? (byte)(entry.Flags | RosterEntry.ReadyFlag) : (byte)(entry.Flags & ~RosterEntry.ReadyFlag);
            roster.Set(seat, entry);
            _roster.Value = roster;
        }

        /// <summary>Host only: how many seats the room has, never fewer than the highest seat taken.</summary>
        public void SetRoomSize(int size)
        {
            if (!IsServer || Mode != SessionMode.Online || Stage != SessionStage.Lobby)
            {
                return;
            }

            Roster roster = _roster.Value;
            int highestTaken = 0;
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                highestTaken = roster.Get(seat).Present ? seat + 1 : highestTaken;
            }

            roster.RoomSize = (byte)Mathf.Clamp(size, Mathf.Max(GameSimulation.MonsterCount, highestTaken), NetProtocol.MaxPlayers);
            _roster.Value = roster;
        }

        /// <summary>
        /// Host only: closes the gaps between seats, everyone in the order of the room they came from (story 113), and
        /// starts the game with everyone seated.
        /// </summary>
        void StartMatch()
        {
            Roster roster = _roster.Value;
            roster.Order(_places);
            roster.Stage = (byte)SessionStage.Match;
            roster.Leaver = -1;
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = roster.Get(seat);
                entry.Wins = 0;
                roster.Set(seat, entry);
            }

            _roster.Value = roster;
            int players = Mathf.Max(GameSimulation.MonsterCount, roster.PresentCount);
            Simulation = new GameSimulation(Config, Random.Range(1, int.MaxValue), players);
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                _seats[seat].Clear();
                if (seat < players && roster.Get(seat).Ai)
                {
                    var brain = new AiBrain(Config.AiFor(_flow.Settings.Difficulty), seat, Random.Range(1, int.MaxValue));
                    brain.Passive = Config.TrainingDummy;
                    _seats[seat].Ai = brain;
                    _flow.ConfigureAiForTesting(brain);
                }
            }

            _rematchVotes = 0;

            // The round begins once every machine has loaded the map (story 118), and so does every round after it.
            Simulation.HoldsNextRound = true;
            OpenGate();
        }

#if AUTOTEST
        /// <summary>
        /// Test builds only: no round begins with the map's introduction (story 126). Most scenarios time a round
        /// from its countdown; the driver sets this for all but the introduction's own.
        /// </summary>
        public static bool MapIntroOffForTesting { get; set; }
#endif

        /// <summary>
        /// Whether a round begun now may start with the map's introduction (story 126). The rules give it to a
        /// match's first round only; the training ground and the tutorial have none.
        /// </summary>
        bool IntroducesMap
        {
            get
            {
#if AUTOTEST
                if (MapIntroOffForTesting)
                {
                    return false;
                }
#endif
                return !Config.TrainingDummy;
            }
        }

        /// <summary>
        /// Host only, in a game alone: ends the map's introduction at once, and the countdown begins (story 126).
        /// In a room it is not skipped: everyone sees the same length.
        /// </summary>
        /// <returns>False when there was none to skip, or this is a room.</returns>
        public bool SkipMapIntro()
        {
            return IsServer && Mode == SessionMode.Single && Simulation != null && Simulation.SkipIntro();
        }

        double _gateOpenedAt;

        /// <summary>Host only: how long the last wait for everyone's map lasted, in seconds. For tests and measuring.</summary>
        public float LastGateSeconds { get; private set; }

        /// <summary>Host only: true when the last wait ended by its time limit, with a machine still loading.</summary>
        public bool LastGateTimedOut { get; private set; }

        /// <summary>Host only: how many rounds have begun after such a wait.</summary>
        public int GatesClosed { get; private set; }

        /// <summary>The number of the map load the room asks for now (story 118); 0 before its first round.</summary>
        public int LoadSerial => _roster.Value.Load;

        /// <summary>True while the host waits for every machine to load the map before a round (story 118).</summary>
        public bool GateOpen => _roster.Value.GateOpen;

        /// <summary>
        /// Host only: asks every machine to load the map for the round to come (story 118). The round begins in
        /// <see cref="UpdateGate"/>, once they have, or once <see cref="GameConfig.MapLoadWaitSeconds"/> have passed.
        /// </summary>
        void OpenGate()
        {
            Roster roster = _roster.Value;
            roster.OpenGate();
            _roster.Value = roster;
            _gateOpenedAt = Time.unscaledTimeAsDouble;
        }

        /// <summary>
        /// Host only, every frame of a game: a set's next round that has come due asks for its map, and a round
        /// whose map everyone has loaded, or has been waited for long enough, begins.
        /// </summary>
        void UpdateGate()
        {
            if (Halted)
            {
                return;
            }

            Roster roster = _roster.Value;
            if (!roster.GateOpen)
            {
                if (Simulation.NextRoundDue)
                {
                    OpenGate();
                }

                return;
            }

            float waited = (float)(Time.unscaledTimeAsDouble - _gateOpenedAt);
            if (roster.GateMayClose(waited, Config.MapLoadWaitSeconds))
            {
                LastGateSeconds = waited;
                LastGateTimedOut = !roster.AllLoaded;
                GatesClosed++;
                roster.CloseGate();
                _roster.Value = roster;
                Simulation.BeginMatch(IntroducesMap);
            }
        }

        /// <summary>
        /// This machine has loaded the map numbered <paramref name="load"/> (story 118). The host notes it; a client
        /// tells the host. Replication: reliable, once a round.
        /// </summary>
        public void ReportMapLoaded(int load)
        {
            if (load <= 0 || load > byte.MaxValue)
            {
                return;
            }

            if (IsServer)
            {
                MarkMapLoaded(HostSlot, (byte)load);
            }
            else
            {
                MapLoadedRpc((byte)load);
            }
        }

        void MarkMapLoaded(int seat, byte load)
        {
            if (Stage != SessionStage.Match)
            {
                return;
            }

            Roster roster = _roster.Value;
            if (roster.MarkLoaded(seat, load))
            {
                _roster.Value = roster;
            }
        }

        [Rpc(SendTo.Server)]
        void MapLoadedRpc(byte load, RpcParams rpcParams = default)
        {
            // Only a player's own seat is marked, and only for the load being waited for: anything else is dropped.
            int slot = SeatOfSender(in rpcParams);
            if (slot > HostSlot)
            {
                MarkMapLoaded(slot, load);
            }
        }

        /// <summary>Asks for another match; every player in the room must ask.</summary>
        public void RequestRematch()
        {
            if (IsServer)
            {
                RegisterRematchVote(HostSlot);
            }
            else
            {
                RequestRematchRpc();
            }
        }

        // ---- every frame

        void Update()
        {
            if (!IsSpawned || _flow == null)
            {
                return;
            }

            if (!IsServer)
            {
                FollowLocalSeat();
            }

            Roster roster = _roster.Value;
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = roster.Get(seat);
                if (entry.Present)
                {
                    _flow.View.SetLook(seat, NetProtocol.SanitizeLook(entry.Look));
                }
                else
                {
                    // An empty seat must not keep the colour of whoever last sat there (story 047).
                    _flow.View.ClearLook(seat);
                }
            }

            // A slow frame is simulated as several short steps, so game time keeps pace with real time.
            float deltaTime = Mathf.Min(Time.deltaTime, MaximumFrameSeconds);
            MonsterInput local = _flow.LocalInput.Sample(_flow.View.MainCamera.transform.position, _flow.View.CameraRig.CurrentFollowDistance, _flow.View.LocalMonsterPosition, AimDistance);
            if (IsServer)
            {
                HostUpdate(deltaTime, in local);
            }
            else if (_localSlot >= 0)
            {
                ClientUpdate(deltaTime, in local);
            }
        }

        void HostUpdate(float deltaTime, in MonsterInput local)
        {
            // The lobby starts the game once everyone seated is ready and there are at least two; a random match
            // (story 088) once all its players are in.
            if (Stage == SessionStage.Lobby)
            {
                Roster gathering = _roster.Value;
                bool start = gathering.QuickMatch
                    ? gathering.PresentCount >= gathering.RoomSize
                    : gathering.PresentCount >= GameSimulation.MonsterCount && gathering.AllReady;
                if (!start)
                {
                    return;
                }

                StartMatch();
            }

            if (Simulation == null)
            {
                return;
            }

            UpdateGate();
            int players = Simulation.PlayerCount;
            if (!_flow.IsPaused && !Halted)
            {
                _inputs[HostSlot] = local;
                for (int seat = 1; seat < players; seat++)
                {
                    _inputs[seat] = _seats[seat].Ai == null && Mode == SessionMode.Online ? ConsumeRemoteInput(seat) : default;
                }

                float remaining = deltaTime;
                while (remaining > 0.00001f)
                {
                    float step = Mathf.Min(remaining, MaximumStepSeconds);
                    remaining -= step;
                    for (int seat = 1; seat < players; seat++)
                    {
                        if (_seats[seat].Ai != null)
                        {
                            _inputs[seat] = _seats[seat].Ai.Decide(Simulation, step);
                        }
                    }

                    Simulation.Tick(step, _inputs);
                    SimulatedSteps++;

                    // Button presses belong to the first step only.
                    for (int seat = 0; seat < players; seat++)
                    {
                        _inputs[seat].Action = false;
                        _inputs[seat].Dash = false;
                        _inputs[seat].CancelGrab = false;
                        _inputs[seat].Jump = false;
                        _inputs[seat].Slap = false;
                        _inputs[seat].UseItem = 0;
                    }
                }

                // Each joined player's input has now acted for this frame more.
                for (int seat = 1; seat < players; seat++)
                {
                    _seats[seat].AckAge = Mathf.Min(_seats[seat].AckAge + deltaTime, NetProtocol.MaximumAckAge);
                }
            }

            bool hasRemote = Mode == SessionMode.Online && NetworkManager.ConnectedClientsIds.Count > 1;
            IReadOnlyList<SimEvent> events = Simulation.Events;
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent simEvent = events[i];
                if (simEvent.Kind == SimEventKind.PhaseChanged && Simulation.Phase == MatchPhase.Finished)
                {
                    CountRound(Simulation.Winner);
                }

                _flow.View.ApplyEvent(simEvent);
                if (hasRemote)
                {
                    EventRpc(simEvent);
                }
            }

            Simulation.ClearEvents();

            Snapshot snapshot = Snapshot.From(Simulation, ++_snapshotSequence, _rematchVotes, 0);
            snapshot.HostTime = HostClock;
            _flow.View.ApplyAuthoritativeSnapshot(in snapshot);

            if (hasRemote && TakeSendTurn(deltaTime, SendInterval))
            {
                // Each player is told which of their inputs the state has seen and for how long, for their prediction.
                Roster roster = _roster.Value;
                for (int seat = 1; seat < players; seat++)
                {
                    RosterEntry entry = roster.Get(seat);
                    if (entry.Present && !entry.Ai)
                    {
                        snapshot.AckInput = _seats[seat].Sequence;
                        snapshot.AckAge = _seats[seat].AckAge;
                        SnapshotRpc(snapshot, RpcTarget.Single(entry.ClientId, RpcTargetUse.Temp));
                    }
                }
            }
        }

        /// <summary>A round has ended: the winner's seat counts it, and an open set goes on by itself (story 039).</summary>
        void CountRound(int winner)
        {
            Roster roster = _roster.Value;
            if (winner >= 0 && winner < NetProtocol.MaxPlayers)
            {
                RosterEntry entry = roster.Get(winner);
                entry.Wins++;
                roster.Set(winner, entry);
                _roster.Value = roster;
            }

            roster.CopyWins(_wins);
            if (MatchRules.SetContinues(_wins, Simulation.PlayerCount, Config.RoundsToWinSet))
            {
                _rematchVotes = 0;
                Simulation.ScheduleNextRound(Config.NextRoundDelaySeconds);
            }
        }

        void ClientUpdate(float deltaTime, in MonsterInput local)
        {
#if AUTOTEST
            ReleaseLaggedForTesting();
            ReleaseBunchedForTesting(Time.unscaledDeltaTime);
#endif
            // A press is sent at once, not at the next turn: on the host it is a whole send interval sooner.
            bool pressed = local.Action || local.Dash || local.CancelGrab || local.Jump || local.UseItem > 0 || local.Board || local.Slap;
            if (local.Action)
            {
#if AUTOTEST
                // A press the host never hears: what was foreseen of it here must be taken back.
                if (!LoseNextActionForTesting)
                {
                    _localActionCount++;
                }

                LoseNextActionForTesting = false;
#else
                _localActionCount++;
#endif
            }

            if (local.Dash)
            {
                _localDashCount++;
            }

            if (local.CancelGrab)
            {
                _localCancelCount++;
            }

            if (local.Jump)
            {
                _localJumpCount++;
            }

            if (local.UseItem > 0)
            {
                _localUseItemCount++;
            }

            if (local.Board)
            {
                _localBoardCount++;
            }

            if (local.Slap)
            {
                _localSlapCount++;
            }

            // This frame's input acts on the prediction from here: the moment the host's answer is measured from.
            double actsFrom = _predictionClock;
            MonsterInput predicted = local;
            float remaining = deltaTime;
            while (remaining > 0.00001f)
            {
                float step = Mathf.Min(remaining, MaximumStepSeconds);
                remaining -= step;
                AdvancePrediction(step, in predicted);

                // Button presses belong to the first step only, as on the host.
                predicted.Action = false;
                predicted.CancelGrab = false;
                predicted.Dash = false;
                predicted.Jump = false;
                predicted.Slap = false;
            }

            if (Stage != SessionStage.Match || (!TakeSendTurn(deltaTime, InputInterval) && !pressed))
            {
                return;
            }

            _inputSequence++;
            _foreseen.MarkInput(_inputSequence, actsFrom);

            // A pull begun or let go this frame goes out in this input: the host's answer is known by it.
            _pull.MarkSent(_inputSequence);
            _dash.MarkSent(_inputSequence);
            _throw.MarkSent(_inputSequence);
            var packet = new InputPacket
            {
                Sequence = _inputSequence,
                Move = local.Move,
                Aim = local.Aim,
                AimHeight = local.AimHeight,
                ActionCount = _localActionCount,
                DashCount = _localDashCount,
                CancelCount = _localCancelCount,
                JumpCount = _localJumpCount,
                JumpHeld = local.JumpHeld,
                ActionHeld = local.ActionHeld,
                AimLeeway = local.AimLeeway,
                UseItemCount = _localUseItemCount,
                BoardCount = _localBoardCount,
                SlapCount = _localSlapCount
            };
#if AUTOTEST
            if (LagSecondsForTesting > 0f)
            {
                _lagged.Enqueue(new Lagged { Due = LagDue(), Kind = LaggedKind.Input, Input = packet });
                return;
            }
#endif
            SubmitInputRpc(packet);
        }

        /// <summary>
        /// Moves the local monster at once, by the same rules as the host's (MovementRules): its run and dash, its
        /// jump, and the way it faces. What the host alone decides (a knockback, a push from another monster)
        /// comes over as an error, which is closed a little every frame.
        /// </summary>
        void AdvancePrediction(float deltaTime, in MonsterInput local)
        {
            if (!_flow.View.HasSnapshot || _localSlot < 0)
            {
                return;
            }

            Snapshot latest = _flow.View.Latest;
            MonsterSnapshot me = latest.Monster(_localSlot);

            // On the Ferris wheel the host's wheel carries the monster (story 078): nothing to foresee. The monster is
            // then drawn as the others are, between the host's states: drawn from the newest alone it moved thirty
            // times a second on a wheel that moved every frame. Foreseeing starts again from where it is drawn.
            if (!_predictionReady || latest.MatchPhase != MatchPhase.Fighting || me.Health <= 0f || latest.WheelRider == _localSlot)
            {
                Snapshot drawn = _flow.View.DrawnFrame;
                _predicted = _localSlot < drawn.Count ? drawn.Monster(_localSlot).Position : me.Position;
                _predictedVelocity = Vector2.zero;
                _dashTimer = 0f;
                _pendingError = Vector2.zero;
                _pendingLift = 0f;
                _jump = default;
                _heightFromHost = false;
                _facing = me.Facing;
                _slapTimer = 0f;
                _shotTimer = 0f;
                _pull.Clear();
                _dash.Clear(_predictionClock + me.DashCooldown);
                _throw.Clear();
                if (_foreseen.Count > 0)
                {
                    _foreseen.Clear();
                }

                _predictionReady = true;
                _flow.View.ClearPredictedLocal();
                return;
            }

            // A throw begun here (story 117): the building is out of the hand and the recovery runs on this clock.
            _throw.Apply(ref me, _predictionClock);
            _shotTimer = Mathf.Max(0f, _shotTimer - deltaTime);

            // The action key (story 117): what it does is begun here on the press, before anything else the frame
            // does, as on the host: a throw, a swing or a shot with something in hand, a pull with nothing. From a
            // throw or a pull on the monster stands still, as in the rules.
            if (local.Action)
            {
                ForeseeHandAction(ref me, in local, deltaTime);
                ForeseePull(in latest, in me, in local, deltaTime);
            }

            bool free = _pull.ActionOf(in me) == (byte)MonsterAction.Free;
            float carry = MovementRules.CarryMultiplier(Config, _layout, me.Held, me.HeldTank);
            float share = NetProtocol.CorrectionShare(deltaTime);

            // The jump, in the rules' own order: the press is remembered, the take-off, then (below) the run and gravity.
            if (_heightFromHost)
            {
                // The host has the monster at a height this machine did not foresee: its height is drawn until it lands.
                _jump.VerticalSpeed = 0f;
                _jump.Height = Mathf.Lerp(_jump.Height, me.Height, 1f - Mathf.Exp(-HostHeightSharpness * deltaTime));
                if (me.Height <= 0f && _jump.Height < 0.05f)
                {
                    _jump = default;
                    _heightFromHost = false;
                }
            }
            else
            {
                _jump.BufferTimer = local.Jump ? Config.JumpBufferSeconds : Mathf.Max(0f, _jump.BufferTimer - deltaTime);
                if (free && _jump.BufferTimer > 0f)
                {
                    float from = _jump.Height;
                    if (MovementRules.TryJump(Config, ref _jump, carry, out bool fromGround))
                    {
                        _flow.View.ApplyForeseenEvent(new SimEvent
                        {
                            Kind = SimEventKind.Jumped,
                            Monster = (sbyte)_localSlot,
                            A = _predicted,
                            Value = fromGround ? 0f : 1f,
                            Value2 = from
                        });
                    }
                }
            }

            // The arm swings at the press (story 097's slap); whether it hit is the host's to say.
            _slapTimer = Mathf.Max(0f, _slapTimer - deltaTime);
            if (local.Slap && free && _slapTimer <= 0f && me.Held == MonsterState.NoBuilding && me.HeldTank == MonsterState.NoTank && me.Weapon == MonsterState.NoItem)
            {
                _slapTimer = Config.SlapCooldownSeconds;
                _flow.View.ForeseeSlap();
            }

            Vector2 toAim = local.Aim - _predicted;
            if (me.Action == (byte)MonsterAction.Stunned)
            {
                _facing = me.Facing;
            }
            else if (toAim.sqrMagnitude > 0.01f)
            {
                _facing = toAim.normalized;
            }

            _predictedVelocity = MovementRules.Accelerate(Config, _predictedVelocity, local.Move, free, _jump.IsAirborne, me.Raging, carry, deltaTime);
            Vector2 displacement = _predictedVelocity * deltaTime;

            // The cooldown is this machine's own (story 117): the host's came a round trip late, so a dash pressed
            // as it ran out here was not foreseen, and the bar filled that much after the dash was free.
            if (free && local.Dash && _dash.Ready(_predictionClock) && _dashTimer <= 0f)
            {
                _dashTimer = Config.DashSeconds;
                _dashDirection = MovementRules.DashDirection(local.Move, _facing);
                _dash.Begin(_predictionClock + deltaTime, Config.DashSeconds, Config.DashCooldownSeconds);
                _flow.View.ApplyForeseenEvent(new SimEvent { Kind = SimEventKind.Dashed, Monster = (sbyte)_localSlot, Other = -1, A = _predicted, B = _dashDirection });
            }

            if (_dashTimer > 0f)
            {
                _dashTimer -= deltaTime;
                displacement = MovementRules.DashStep(Config, _dashDirection, carry, me.Raging, deltaTime);
            }

            // What the last state from the host showed to be wrong closes a little every frame.
            Vector2 push = _pendingError * share;
            _pendingError -= push;
            _predicted += displacement + push;
            _flow.View.ResolveLocalCollisions(ref _predicted);

            float lift = 0f;
            if (!_heightFromHost)
            {
                if (_jump.IsAirborne)
                {
                    lift = _pendingLift * share;
                    _pendingLift -= lift;
                    _jump.Height += lift;
                    if (_jump.Height <= 0f && _jump.VerticalSpeed <= 0f)
                    {
                        // Corrected down to the ground: the step below lands it.
                        _jump.Height = 0.0001f;
                    }
                }
                else
                {
                    _pendingLift = 0f;
                }

                if (MovementRules.StepHeight(Config, ref _jump, local.JumpHeld, deltaTime, out float impactSpeed))
                {
                    _flow.View.ApplyForeseenEvent(new SimEvent
                    {
                        Kind = SimEventKind.Landed,
                        Monster = (sbyte)_localSlot,
                        A = _predicted,
                        Value = impactSpeed
                    });
                }
            }

            _foreseen.Shift(push, lift);
            _predictionClock += deltaTime;
            _foreseen.Record(_predictionClock, _predicted, _jump.Height);
            _flow.View.SetPredictedLocal(_predicted, _facing, _jump.Height, _dashTimer > 0f);

            int pulled = _pull.Building;
            ShowPullChange(_pull.Advance(_predictionClock, deltaTime, local.ActionHeld, local.CancelGrab), pulled);
            ShowThrowChange(_throw.Advance(_predictionClock));
            _flow.View.SetPredictedPull(_pull, _predictionClock);
            _flow.View.SetPredictedDash(_dash, _predictionClock);
            _flow.View.SetPredictedThrow(_throw, _predictionClock);
        }

        /// <summary>
        /// The action key with something in hand (story 117), as the rules take it: the hammer swings, the water gun
        /// squirts, the building is thrown, each on the frame of the press. What they hit, the wear and the damage
        /// are the host's to say. A shell from a tank in hand is left to the host.
        /// </summary>
        void ForeseeHandAction(ref MonsterSnapshot me, in MonsterInput local, float deltaTime)
        {
            if (_pull.ActionOf(in me) != (byte)MonsterAction.Free)
            {
                return;
            }

            if (me.Weapon == (int)GroundItemKind.Hammer)
            {
                if (_slapTimer <= 0f)
                {
                    _slapTimer = Config.HammerCooldownSeconds;
                    _flow.View.ForeseeHammer();
                }

                return;
            }

            _isStandingHere ??= index => _flow.View.IsStanding(index);
            if (me.Weapon != MonsterState.NoItem)
            {
                if (_shotTimer <= 0f && me.WeaponUses > 0)
                {
                    _shotTimer = Config.WaterIntervalSeconds;
                    FlightPath stream = ShotRules.PlanWater(Config, _layout, _isStandingHere, _predicted, _jump.Height, _facing, local.Aim, local.AimHeight);
                    _flow.View.ForeseeWater(in stream, _leadSeconds);
                }

                return;
            }

            if (me.HeldTank != MonsterState.NoTank || me.Held < 0 || me.Held >= _layout.Length || _throw.Active)
            {
                return;
            }

            BuildingSize size = _layout[me.Held].Size;
            FlightPath flight = ShotRules.PlanThrow(Config, _layout, _isStandingHere, _predicted, _jump.Height, size, local.Aim);

            // Thrown at the end of this frame: the rules' own step throws it and counts the recovery from the next.
            _throw.Begin(_predictionClock + deltaTime, me.Held, Config.ThrowRecoverySeconds);
            _flow.View.ForeseeThrow(me.Held, size, in flight, _leadSeconds);
            _throw.Apply(ref me, _predictionClock);
        }

        /// <summary>A throw foreseen here that the host did not make: the flight shown is taken back.</summary>
        void ShowThrowChange(ThrowChange change)
        {
            if (change == ThrowChange.RolledBack)
            {
                _flow.View.ForgetForeseenThrow();
            }
        }

        /// <summary>
        /// The action key with empty hands: what the rules would pull up from where this machine has its monster
        /// (<see cref="PullRules"/>) starts coming up now, and its rumble is heard now. The host may yet refuse it.
        /// </summary>
        void ForeseePull(in Snapshot latest, in MonsterSnapshot me, in MonsterInput local, float deltaTime)
        {
            if (_pull.IsPulling || _pull.ActionOf(in me) != (byte)MonsterAction.Free || _jump.IsAirborne
                || me.Held != MonsterState.NoBuilding || me.HeldTank != MonsterState.NoTank || me.Weapon != MonsterState.NoItem)
            {
                return;
            }

            if (_canPull == null)
            {
                // A building another monster has begun to pull up is theirs (story 096); a tower only while raging.
                _canPull = index => _flow.View.IsStanding(index) && GrabTargeting.CanLift(_layout[index].Size, _pullRaging) && !_pullWorld.BuildingPulledByAnother(index, _localSlot);
                _pullTankAt = index => _pullWorld.Tank(index).ToState();
                _pullTankTaken = index => _pullWorld.TankTaken(index);
            }

            _pullWorld = latest;
            _pullRaging = me.Raging;
            PullRules.Choose(_predicted, local.Aim, PullRules.AimSlack(Config, local.AimLeeway), _layout, Config, _canPull,
                latest.TankCount, _pullTankAt, _pullTankTaken, out int building, out int tank);
            if (building < 0 && tank < 0)
            {
                return;
            }

            float seconds = tank >= 0 ? PullRules.TankSeconds(Config, me.Raging) : PullRules.BuildingSeconds(Config, _layout[building].Size, me.Raging);

            // Begun at the end of this frame with the gauge empty: the rules' own step starts the pull and counts from the next.
            _pull.Begin(_predictionClock + deltaTime, building, tank, seconds);
#if AUTOTEST
            PullsForeseenForTesting++;
#endif
            if (building >= 0)
            {
                _flow.View.ApplyForeseenEvent(new SimEvent { Kind = SimEventKind.GrabStarted, Monster = (sbyte)_localSlot, Building = (short)building });
            }
        }

        /// <summary>How long the pull a state shows takes, by the rules; 0 when it shows none.</summary>
        float HostPullSeconds(in MonsterSnapshot mine)
        {
            if (mine.Action == (byte)MonsterAction.Eating)
            {
                return Config.SnackEatSeconds;
            }

            if (mine.Action != (byte)MonsterAction.Grabbing)
            {
                return 0f;
            }

            if (mine.GrabTank != MonsterState.NoTank)
            {
                return PullRules.TankSeconds(Config, mine.Raging);
            }

            return mine.Grabbing >= 0 && mine.Grabbing < _layout.Length ? PullRules.BuildingSeconds(Config, _layout[mine.Grabbing].Size, mine.Raging) : 0f;
        }

        /// <summary>
        /// The pull ended on this machine before the host's word of it: the key was let go, or the host did not
        /// start it. The rumble stops and the cancel is heard now, and the host's own word, if it comes, is not
        /// heard a second time.
        /// </summary>
        void ShowPullChange(PullChange change, int building)
        {
            if ((change != PullChange.LetGo && change != PullChange.RolledBack) || _pull.Action != MonsterAction.Grabbing)
            {
                return;
            }

            if (change == PullChange.RolledBack)
            {
                _flow.View.ForgetForeseenPull();
            }

            _flow.View.ApplyForeseenEvent(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = (sbyte)_localSlot, Building = (short)building });
        }

        /// <summary>An event from the host. Its word that it broke this machine's pull off (a hit) ends the forecast of it.</summary>
        void TakeEvent(in SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.GrabCancelled && simEvent.Monster == _localSlot && !_flow.View.AwaitsForeseenPullEnd)
            {
                _pull.EndedByHost();
            }

            _flow.View.ApplyEvent(simEvent);
        }

        /// <summary>
        /// A state from the host: where it has this machine's monster is measured against where this machine had
        /// foreseen it for the same moment (PredictionHistory). The error is not taken at once but left for the
        /// frames to close; only one too large to smooth moves the monster there and then.
        /// </summary>
        /// <param name="newest">False for a state that came after a newer one: the pull is not judged by it.</param>
        void Reconcile(in Snapshot snapshot, bool newest)
        {
            if (!_predictionReady || snapshot.MatchPhase != MatchPhase.Fighting || _localSlot < 0 || _localSlot >= snapshot.Count)
            {
                return;
            }

            MonsterSnapshot mine = snapshot.Monster(_localSlot);
            if (newest)
            {
                // The pull (story 117): a state that has seen the press confirms it, moves it or rolls it back.
                bool timed = _foreseen.TryMoment(snapshot.AckInput, snapshot.AckAge, out double moment);
                if (timed)
                {
                    _leadSeconds = (float)System.Math.Max(0d, _predictionClock - moment);
                }

                int pulled = _pull.Building;
                ShowPullChange(_pull.Reconcile(in mine, HostPullSeconds(in mine), snapshot.AckInput, timed, moment, _predictionClock), pulled);

                // The dash and the throw (story 117): what the host says of a press it has heard corrects them.
                if (_dash.Reconcile(mine.DashCooldown, mine.Dashing, snapshot.AckInput, timed, moment, _predictionClock))
                {
                    // The host refused a dash begun here (stunned a moment before the press reached it): it stops.
                    _dashTimer = 0f;
                }

                ShowThrowChange(_throw.Reconcile(in mine, snapshot.AckInput, _predictionClock));
            }

            bool known = _foreseen.TryReference(snapshot.AckInput, snapshot.AckAge, out Vector2 reference, out float referenceHeight);
            Vector2 error = NetProtocol.PredictionError(known ? reference : _predicted, mine.Position, out bool snapped);
#if AUTOTEST
            CorrectionsForTesting++;
            CorrectionMetresForTesting += known || snapped ? error.magnitude : 0f;
            LargestCorrectionForTesting = Mathf.Max(LargestCorrectionForTesting, known || snapped ? error.magnitude : 0f);
            SnapsForTesting += snapped ? 1 : 0;
#endif
            if (snapped)
            {
                _predicted += error;
                _foreseen.Shift(error, 0f);
                _pendingError = Vector2.zero;
                _predictedVelocity = Vector2.zero;
                _dashTimer = 0f;
                return;
            }

            if (!known)
            {
                // The host has not yet answered an input this machine remembers: nothing to measure against.
                return;
            }

            _pendingError = error;
            if (_heightFromHost)
            {
                return;
            }

            float lift = mine.Height - referenceHeight;
            if (Mathf.Abs(lift) > HeightTrustMetres)
            {
                _heightFromHost = true;
                _pendingLift = 0f;
                _flow.View.ForgetForeseen();
            }
            else
            {
                _pendingLift = lift;
            }
        }

#if AUTOTEST
        // Hooks for the scripted tests. They are not in a build made for players (SEC-010).

        /// <summary>Sends a name without cleaning it first, to exercise the host's own cleaning.</summary>
        public void SubmitRawNameForTesting(string raw)
        {
            SubmitNameRpc(new FixedString64Bytes(raw));
        }

        /// <summary>Pushes the prediction off course, to exercise the correction path.</summary>
        public void OffsetPredictionForTesting(Vector2 offset)
        {
            _predicted += offset;
            _foreseen.Shift(offset, 0f);
        }
#endif

        MonsterInput ConsumeRemoteInput(int slot)
        {
            Seat seat = _seats[slot];
            var input = new MonsterInput
            {
                Move = seat.Input.Move,
                Aim = seat.Input.Aim,
                AimHeight = seat.Input.AimHeight,
                Action = seat.Input.ActionCount != seat.ActionSeen,
                Dash = seat.Input.DashCount != seat.DashSeen,
                CancelGrab = seat.Input.CancelCount != seat.CancelSeen,
                Jump = seat.Input.JumpCount != seat.JumpSeen,
                JumpHeld = seat.Input.JumpHeld,
                ActionHeld = seat.Input.ActionHeld,
                AimLeeway = seat.Input.AimLeeway,

                // A client's press of eat (story 075): the rules eat from its pouch.
                UseItem = seat.Input.UseItemCount != seat.UseItemSeen ? (byte)((int)ItemKind.Snack + 1) : (byte)0,

                // A client's press of the board key (story 089).
                Board = seat.Input.BoardCount != seat.BoardSeen,

                // A client's press of the slap key (story 097).
                Slap = seat.Input.SlapCount != seat.SlapSeen
            };
            seat.SlapSeen = seat.Input.SlapCount;
            seat.BoardSeen = seat.Input.BoardCount;
            seat.UseItemSeen = seat.Input.UseItemCount;
            seat.JumpSeen = seat.Input.JumpCount;
            seat.CancelSeen = seat.Input.CancelCount;
            seat.ActionSeen = seat.Input.ActionCount;
            seat.DashSeen = seat.Input.DashCount;
            return input;
        }

        void RegisterRematchVote(int slot)
        {
            // Between rounds of an open set the next round is already on its way; so is one whose map is being
            // loaded (story 118).
            if (Simulation == null || Simulation.Phase != MatchPhase.Finished || Simulation.NextRoundScheduled || Halted || GateOpen)
            {
                return;
            }

            _rematchVotes |= (byte)(1 << slot);
            byte needed = RematchVotesNeeded;
            if ((_rematchVotes & needed) == needed)
            {
                _rematchVotes = 0;
                AllWins();
                if (MatchRules.SetWinner(_wins, Simulation.PlayerCount, Config.RoundsToWinSet) != MatchRules.Undecided)
                {
                    // The set was decided, so the next round opens a new one.
                    Roster roster = _roster.Value;
                    for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
                    {
                        RosterEntry entry = roster.Get(seat);
                        entry.Wins = 0;
                        roster.Set(seat, entry);
                    }

                    _roster.Value = roster;
                }

                OpenGate();
            }
        }

        /// <summary>The votes a rematch needs: one from every player in the room; the AI does not vote.</summary>
        public byte RematchVotesNeeded
        {
            get
            {
                byte needed = 0;
                Roster roster = _roster.Value;
                for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
                {
                    RosterEntry entry = roster.Get(seat);
                    if (entry.Present && !entry.Ai)
                    {
                        needed |= (byte)(1 << seat);
                    }
                }

                return needed;
            }
        }

        /// <summary>The seat a message came from, or -1 for a machine without one.</summary>
        int SeatOfSender(in RpcParams rpcParams)
        {
            return _roster.Value.SeatOf(rpcParams.Receive.SenderClientId);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        void SubmitInputRpc(InputPacket packet, RpcParams rpcParams = default)
        {
            int slot = SeatOfSender(in rpcParams);
            if (slot <= HostSlot || Simulation == null || slot >= Simulation.PlayerCount
                || (short)(packet.Sequence - _seats[slot].Sequence) <= 0
                || !NetProtocol.TrySanitize(ref packet, Config.ArenaHalfSize * 3f))
            {
                return;
            }

            _seats[slot].Sequence = packet.Sequence;
            _seats[slot].Input = packet;
            _seats[slot].AckAge = 0f;
        }

        [Rpc(SendTo.Server)]
        void SubmitNameRpc(FixedString64Bytes playerName, RpcParams rpcParams = default)
        {
            int slot = SeatOfSender(in rpcParams);
            if (slot <= HostSlot || !_seats[slot].NameGate.Allow(Time.unscaledTime))
            {
                return;
            }

            Roster roster = _roster.Value;
            RosterEntry entry = roster.Get(slot);
            entry.Name = new FixedString64Bytes(NetProtocol.SanitizeName(playerName.ToString()));
            roster.Set(slot, entry);
            _roster.Value = roster;
        }

        [Rpc(SendTo.Server)]
        void SubmitLookRpc(int look, RpcParams rpcParams = default)
        {
            int slot = SeatOfSender(in rpcParams);
            if (slot <= HostSlot || !_seats[slot].LookGate.Allow(Time.unscaledTime))
            {
                return;
            }

            Roster roster = _roster.Value;
            RosterEntry entry = roster.Get(slot);
            entry.Look = NetProtocol.SanitizeLook(look);
            roster.Set(slot, entry);
            _roster.Value = roster;
        }

        [Rpc(SendTo.Server)]
        void SetReadyRpc(bool ready, RpcParams rpcParams = default)
        {
            int slot = SeatOfSender(in rpcParams);
            if (slot > HostSlot)
            {
                SetSeatReady(slot, ready);
            }
        }

#if AUTOTEST
        /// <summary>Host only, test builds only: puts a look on a seat as if its player had chosen it.</summary>
        public void SetLookForTesting(int slot, int look)
        {
            if (!IsServer)
            {
                return;
            }

            Roster roster = _roster.Value;
            RosterEntry entry = roster.Get(slot);
            entry.Look = NetProtocol.SanitizeLook(look);
            roster.Set(slot, entry);
            _roster.Value = roster;
        }

        /// <summary>Sends a look without cleaning it first, to exercise the cleaning on the host.</summary>
        public void SubmitRawLookForTesting(int look)
        {
            SubmitLookRpc(look);
        }

        /// <summary>Sends a name a number of times in one go, to exercise the host's limit on renaming.</summary>
        public void FloodNamesForTesting(int count)
        {
            for (int i = 0; i < count; i++)
            {
                SubmitNameRpc(new FixedString64Bytes("flood" + i));
            }
        }
#endif

        [Rpc(SendTo.Server)]
        void RequestRematchRpc(RpcParams rpcParams = default)
        {
            int slot = SeatOfSender(in rpcParams);
            if (slot > HostSlot)
            {
                RegisterRematchVote(slot);
            }
        }

#if AUTOTEST
        /// <summary>
        /// Host only, and only in test builds: sends what an altered host could — a name written as
        /// markup, a throw of a building that does not exist, an event of a kind that does not exist,
        /// and a state in which a monster holds a building that does not exist.
        /// </summary>
        public void SendMalformedForTesting()
        {
            Roster roster = _roster.Value;
            RosterEntry host = roster.Get(HostSlot);
            host.Name = new FixedString64Bytes("<size=900>X");
            roster.Set(HostSlot, host);
            _roster.Value = roster;
            EventRpc(new SimEvent { Kind = SimEventKind.ThrowStarted, Building = 30000, Size = 1 });
            EventRpc(new SimEvent { Kind = (SimEventKind)200 });
            Snapshot state = Snapshot.From(Simulation, _snapshotSequence + 1, _rematchVotes, 0);
            state.Monster0.Held = 30000;
            SnapshotRpc(state, RpcTarget.NotServer);
        }
#endif

        // What the host sends is checked before it is drawn from (SEC-002): building and slot numbers
        // index arrays here, and a host need not be an honest copy of this game. A refused message is
        // dropped and counted; nothing is logged, so a flood of them cannot fill the log.
        //
        // Only the host may send these two (security review 2026-12-05, finding 1). Netcode lets any
        // client invoke an Rpc unless it is told otherwise, and the host then passes a client's call on
        // to the other clients: a player in the room could send every other player a state and events
        // of their own making. With InvokePermission.Server the host passes nothing on and a receiver
        // drops whatever does not come from the host.

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        void SnapshotRpc(Snapshot snapshot, RpcParams rpcParams)
        {
            if (IsServer)
            {
                // The host draws from its own simulation, never from a state sent to it.
                return;
            }

            if (!NetProtocol.TrySanitize(ref snapshot, _layout.Length, Config.ArenaHalfSize))
            {
                RefusedFromHost++;
                return;
            }

#if AUTOTEST
            if (LagSecondsForTesting > 0f)
            {
                _lagged.Enqueue(new Lagged { Due = LagDue(), Kind = LaggedKind.State, State = snapshot });
                return;
            }

            if (BunchSecondsForTesting > 0f)
            {
                _bunched.Add(snapshot);
                return;
            }
#endif
            TakeSnapshot(in snapshot);
        }

        void TakeSnapshot(in Snapshot snapshot)
        {
            _flow.View.ApplyRemoteSnapshot(in snapshot);
            Reconcile(in snapshot, _flow.View.HasSnapshot && _flow.View.Latest.Sequence == snapshot.Sequence);
        }

#if AUTOTEST
        /// <summary>
        /// Test builds only: states from the host are held and let go together every this many
        /// seconds, the way a phone's power-saving Wi-Fi delivers them. 0 lets each through at once.
        /// </summary>
        public float BunchSecondsForTesting { get; set; }

        readonly System.Collections.Generic.List<Snapshot> _bunched = new System.Collections.Generic.List<Snapshot>(16);
        float _bunchTimer;

        void ReleaseBunchedForTesting(float deltaTime)
        {
            _bunchTimer += deltaTime;
            if (_bunchTimer < BunchSecondsForTesting && BunchSecondsForTesting > 0f)
            {
                return;
            }

            _bunchTimer = 0f;
            foreach (Snapshot held in _bunched)
            {
                TakeSnapshot(in held);
            }

            _bunched.Clear();
        }
#endif

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void EventRpc(SimEvent simEvent)
        {
            if (IsServer)
            {
                // The host has already applied its own events; one sent to it is not the host's.
                return;
            }

            if (!NetProtocol.TrySanitize(ref simEvent, _layout.Length, Config.BuildDevices().Length, GameConfig.BuildingSizeCount))
            {
                RefusedFromHost++;
                return;
            }

#if AUTOTEST
            if (LagSecondsForTesting > 0f)
            {
                _lagged.Enqueue(new Lagged { Due = LagDue(), Kind = LaggedKind.Event, Event = simEvent });
                return;
            }
#endif
            TakeEvent(in simEvent);
        }

#if AUTOTEST
        /// <summary>
        /// Test builds only, on a client: everything it sends and receives waits this many seconds on the way, as on
        /// a route through a relay. 0 lets everything through at once.
        /// </summary>
        public float LagSecondsForTesting { get; set; }

        /// <summary>Test builds only: up to this many more seconds, by chance, on each message held by <see cref="LagSecondsForTesting"/>.</summary>
        public float LagJitterSecondsForTesting { get; set; }

        /// <summary>Test builds only: how many states corrected the prediction, by how much in all and at most, and how many were snaps.</summary>
        public int CorrectionsForTesting { get; private set; }
        public float CorrectionMetresForTesting { get; private set; }
        public float LargestCorrectionForTesting { get; private set; }
        public int SnapsForTesting { get; private set; }

        /// <summary>Test builds only, on a client: how many pulls it foresaw, how many the host refused or broke off, and where the forecast stands.</summary>
        public int PullsForeseenForTesting { get; private set; }
        public int PullRollBacksForTesting => _pull.RollBacks;

        /// <summary>Seconds until this machine has its own dash free again (story 117).</summary>
        public float DashLeftForTesting => _dash.Left(_predictionClock);

        /// <summary>How many times the host's cooldown moved this machine's own, and how many dashes begun here it refused.</summary>
        public int DashCorrectionsForTesting => _dash.Corrections;
        public int DashRefusalsForTesting => _dash.Refusals;

        /// <summary>How many throws shown at the press were taken back.</summary>
        public int ThrowRollBacksForTesting => _throw.RollBacks;

        /// <summary>The next press of the action key is not told to the host, as if it were lost on the way.</summary>
        public bool LoseNextActionForTesting { get; set; }

        /// <summary>The round trip as the last state from the host showed it, in seconds.</summary>
        public float LeadSecondsForTesting => _leadSeconds;
        public PullStage PullStageForTesting => _pull.Stage;

        enum LaggedKind : byte
        {
            State,
            Event,
            Input
        }

        struct Lagged
        {
            public double Due;
            public LaggedKind Kind;
            public Snapshot State;
            public SimEvent Event;
            public InputPacket Input;
        }

        readonly Queue<Lagged> _lagged = new Queue<Lagged>(64);
        double _lastLagDue;

        /// <summary>When a message held now is let go: messages keep their order.</summary>
        double LagDue()
        {
            double due = Time.unscaledTimeAsDouble + LagSecondsForTesting + (LagJitterSecondsForTesting * Random.value);
            _lastLagDue = System.Math.Max(_lastLagDue, due);
            return _lastLagDue;
        }

        void ReleaseLaggedForTesting()
        {
            double now = Time.unscaledTimeAsDouble;
            while (_lagged.Count > 0 && _lagged.Peek().Due <= now)
            {
                Lagged held = _lagged.Dequeue();
                switch (held.Kind)
                {
                    case LaggedKind.State:
                        TakeSnapshot(in held.State);
                        break;
                    case LaggedKind.Event:
                        TakeEvent(in held.Event);
                        break;
                    default:
                        SubmitInputRpc(held.Input);
                        break;
                }
            }
        }
#endif
    }
}
