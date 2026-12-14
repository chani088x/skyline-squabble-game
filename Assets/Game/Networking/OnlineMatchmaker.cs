using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SkylineSquabble.Gameplay;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// The online services a random match needs (story 088): signing in, a lobby to gather four players in, and a
    /// relay to carry their match. Unity's services in the game (<see cref="UgsOnlineBackend"/>), a stand-in in tests.
    /// </summary>
    public interface IOnlineBackend
    {
        /// <summary>Signs this machine in, once; returns its player id.</summary>
        Task<string> SignInAsync();

        /// <summary>
        /// Joins an open lobby of this protocol version and map, or opens one of <paramref name="size"/> places;
        /// publishes this player's name and hosting score with it. Returns the lobby's id.
        /// </summary>
        Task<string> JoinOrOpenAsync(ushort version, int map, int size, string name, int score);

        /// <summary>The lobby's players as every player reads them, and whether this machine keeps the lobby alive.</summary>
        Task<LobbyRead> ReadAsync(string lobbyId);

        /// <summary>The open lobbies of this protocol version and map, with how many players each has.</summary>
        Task<IReadOnlyList<OpenLobby>> ListOpenAsync(ushort version, int map);

        /// <summary>
        /// Joins the lobby <paramref name="lobbyId"/>; if it has filled up or closed meanwhile, joins or opens one as
        /// <see cref="JoinOrOpenAsync"/>. Returns the lobby's id.
        /// </summary>
        Task<string> MoveToAsync(string lobbyId, ushort version, int map, int size, string name, int score);

        /// <summary>Keeps the lobby listed (its owner only).</summary>
        Task HeartbeatAsync(string lobbyId);

        /// <summary>
        /// The lobby's owner only: writes the code to reach this machine's match into the lobby's own data, which the
        /// service lets nobody but the owner write.
        /// </summary>
        Task PublishCodeAsync(string lobbyId, string code);

        /// <summary>Leaves the lobby (its last player closes it).</summary>
        Task LeaveAsync(string lobbyId);

        /// <summary>Reserves a relay for this machine to host <paramref name="guests"/> others; returns its data and code.</summary>
        Task<(RelayServerData Relay, string Code)> HostRelayAsync(int guests);

        /// <summary>Reaches a host's relay by its code.</summary>
        Task<RelayServerData> JoinRelayAsync(string code);

        /// <summary>The online rooms of this protocol version and size with a free seat, the oldest first (story 090).</summary>
        Task<IReadOnlyList<OnlineRoom>> ListRoomsAsync(ushort version, int size);

        /// <summary>
        /// Opens an online room of <paramref name="size"/> seats on <paramref name="map"/>, named after this player
        /// (story 090); publishes the player's name, hosting score and look with it. Returns the lobby's id.
        /// </summary>
        Task<string> OpenRoomAsync(ushort version, int map, int size, string name, int score, int look);

        /// <summary>
        /// Takes a seat in the online room <paramref name="lobbyId"/>. Throws <see cref="RoomUnavailableException"/>
        /// when it is full, gone or already starting.
        /// </summary>
        Task<string> JoinRoomAsync(string lobbyId, string name, int score, int look);

        /// <summary>Says in the room whether this player is ready.</summary>
        Task SetReadyAsync(string lobbyId, bool ready);

        /// <summary>The room's owner only: shuts the room to newcomers once its match is starting.</summary>
        Task CloseRoomAsync(string lobbyId);
    }

    /// <summary>A lobby as one player read it.</summary>
    public struct LobbyRead
    {
        public List<MatchPlayer> Players;
        public bool Owner;

        /// <summary>
        /// The player id of the lobby's owner, as the service names it: the one who opened it, or whom it passed to.
        /// The owner hosts the match (security review 2026-12-05, finding 2).
        /// </summary>
        public string OwnerId;

        /// <summary>
        /// The code to reach the owner's match (<see cref="QuickMatchPlan.HostCode"/>): from the lobby's own data,
        /// written by the owner of now; empty until then.
        /// </summary>
        public string HostCode;

        /// <summary>The lobby's seats and map, and its name (an online room is named after whoever opened it).</summary>
        public int Size;
        public int Map;
        public string Name;
    }

    /// <summary>An online room that cannot be entered or read any more: full, gone, or already starting (story 090).</summary>
    public sealed class RoomUnavailableException : Exception
    {
        public RoomUnavailableException(string message, Exception inner = null)
            : base(message, inner)
        {
        }
    }

    /// <summary>
    /// Finds a random match of four (story 088): signs in, joins or opens a lobby, waits for four, and then hosts
    /// or joins by <see cref="QuickMatchPlan"/>: the lobby's owner hosts through the relay and the others connect to
    /// it. The owner also keeps the lobby listed. The game's flow starts the session
    /// when this says to, and calls <see cref="Leave"/> once the match begins or is given up.
    /// Also lists, opens and joins online rooms (story 090): a room starts once at least two are in and all are
    /// ready, and then the room's owner hosts in the same way.
    /// </summary>
    public sealed class OnlineMatchmaker : MonoBehaviour
    {
        /// <summary>Where the search stands, for the matching screen.</summary>
        public enum Phase : byte
        {
            Idle = 0,
            SigningIn = 1,
            Waiting = 2,
            Connecting = 3,

            /// <summary>Reading the list of online rooms (story 090).</summary>
            Browsing = 4,

            /// <summary>Seated in an online room, waiting for everyone to be ready (story 090).</summary>
            InRoom = 5
        }

        /// <summary>Why the last search or room ended without a match.</summary>
        public enum Failure : byte
        {
            None = 0,

            /// <summary>The services could not be reached or refused.</summary>
            Online = 1,

            /// <summary>The room picked is full, gone or already starting.</summary>
            RoomGone = 2
        }

        /// <summary>The services used; set before the first search (the scene builder, or a test).</summary>
        public IOnlineBackend Backend { get; set; }

        public Phase Current { get; private set; }

        /// <summary>How many players are in the lobby while waiting.</summary>
        public int Players { get; private set; }

        /// <summary>How many a match needs.</summary>
        public int Needed { get; private set; } = 4;

        /// <summary>This machine hosts: start the session as host with this relay, for this many players.</summary>
        public event Action<RelayServerData, int> HostReady;

        /// <summary>
        /// Another machine hosts: connect to it with this relay, as the player at this place in the lobby's seat order
        /// (story 113, <see cref="RoomPlan.SeatRankOf"/>), so the match seats everyone as the room listed them.
        /// </summary>
        public event Action<RelayServerData, int> JoinReady;

        /// <summary>The search failed; <see cref="LastFailure"/> says how, and the log says why.</summary>
        public event Action Failed;

        /// <summary>
        /// This machine hosts a room's match and fewer players than it waits for are left in the room (one gave up
        /// before connecting): the match should begin with this many.
        /// </summary>
        public event Action<int> HostPlayersChanged;

        public Failure LastFailure { get; private set; }

        /// <summary>The online rooms listed while browsing (story 090).</summary>
        public IReadOnlyList<OnlineRoom> Rooms => _rooms;

        /// <summary>Changes whenever <see cref="Rooms"/> would look different on screen, and once the first listing is read.</summary>
        public int RoomsRevision { get; private set; }

        /// <summary>True once the room list has been read at least once since browsing began.</summary>
        public bool RoomsRead { get; private set; }

        /// <summary>The players in the online room this machine sits in, in the order they came in (story 090).</summary>
        public IReadOnlyList<MatchPlayer> RoomPlayers => _roomPlayers;

        /// <summary>This machine's player id once signed in.</summary>
        public string Me { get; private set; } = string.Empty;

        /// <summary>The player id of the room's owner: whoever opened it, or whom it passed to when they left.</summary>
        public string RoomOwner { get; private set; } = string.Empty;

        /// <summary>The seats of the room this machine sits in.</summary>
        public int RoomSize { get; private set; }

        /// <summary>The map of the room this machine sits in.</summary>
        public int RoomMap { get; private set; }

        /// <summary>True while this machine sits in an online room, until its match begins.</summary>
        public bool InRoom => _roomMode && (Current == Phase.InRoom || Current == Phase.Connecting);

        /// <summary>True while this machine's player says they are ready in the room.</summary>
        public bool LocalReady => _wantReady;

        /// <summary>True once everyone in the room is ready and the match is being reached: ready can no longer change.</summary>
        public bool RoomStarting => _roomMode && (Current == Phase.Connecting || _starting);

        readonly List<OnlineRoom> _rooms = new List<OnlineRoom>();
        readonly List<MatchPlayer> _roomPlayers = new List<MatchPlayer>();
        int _search;
        string _lobby;
        bool _roomMode;
        bool _wantReady;
        bool _sentReady;
        bool _starting;

        /// <summary>Starts looking for a match; a search already running is given up first.</summary>
        public void Begin(GameConfig config, string name, int map)
        {
            Leave();
            int search = ++_search;
            LastFailure = Failure.None;
            Needed = config.QuickMatchPlayers;
            Players = 0;
            Current = Phase.SigningIn;
            _ = Run(search, config, name, map);
        }

        /// <summary>True while this game holds a seat in an online lobby: searching, in a room, or in their match.</summary>
        public bool InLobby => _lobby != null;

        /// <summary>The last leave sent to the services: done once the lobby has let this player go, or refused to.</summary>
        public Task Leaving { get; private set; } = Task.CompletedTask;

        /// <summary>Gives the search up, or leaves the lobby once the match has begun.</summary>
        public void Leave()
        {
            _search++;
            Current = Phase.Idle;
            _roomMode = false;
            _starting = false;
            _wantReady = false;
            _sentReady = false;
            _roomPlayers.Clear();
            if (_lobby != null && Backend != null)
            {
                string lobby = _lobby;
                _lobby = null;
                Leaving = LeaveQuietly(lobby);
            }
        }

        async Task LeaveQuietly(string lobby)
        {
            try
            {
                await Backend.LeaveAsync(lobby);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[online] leaving the lobby: " + error.Message);
            }
        }

        /// <summary>An error and the errors inside it, on one line: the services wrap their reasons.</summary>
        static string Describe(Exception error)
        {
            var text = new System.Text.StringBuilder(error.GetType().Name + ": " + error.Message);
            var inner = new List<Exception>();
            if (error is AggregateException many)
            {
                inner.AddRange(many.InnerExceptions);
            }
            else if (error.InnerException != null)
            {
                inner.Add(error.InnerException);
            }

            for (int i = 0; i < inner.Count && i < 4; i++)
            {
                text.Append(" | " + Describe(inner[i]));
            }

            return text.ToString();
        }

        async Task Run(int search, GameConfig config, string name, int map)
        {
            try
            {
                if (Backend == null)
                {
                    throw new InvalidOperationException("no online services");
                }

                string me = await Backend.SignInAsync();
                if (search != _search)
                {
                    return;
                }

                int score = DeviceScore.Of(DeviceFacts.OfThisMachine(), config.HostScoreWeights);
                Current = Phase.Waiting;
                string joined = await Backend.JoinOrOpenAsync(NetProtocol.Version, map, Needed, name, score);
                if (search != _search)
                {
                    // Given up while joining: the lobby just joined is left at once.
                    _ = LeaveQuietly(joined);
                    return;
                }

                _lobby = joined;
                Debug.Log("[online] in lobby " + _lobby + " with a hosting score of " + score);
                float heartbeat = 0f;
                float merge = 0f;
                int shown = -1;
                bool hosting = false;
                while (search == _search)
                {
                    LobbyRead read = await Backend.ReadAsync(_lobby);
                    if (search != _search)
                    {
                        return;
                    }

                    Players = read.Players.Count;
                    if (Players != shown)
                    {
                        shown = Players;
                        Debug.Log("[online] lobby " + _lobby + ": " + Players + " of " + Needed);
                    }

                    QuickMatchStep step = QuickMatchPlan.Decide(read.Players, me, read.OwnerId, read.HostCode, Needed, out string code);

                    // A machine already on its way into another's match does not open one of its own, should the
                    // lobby pass to it meanwhile.
                    if (step == QuickMatchStep.Host && !hosting && Current != Phase.Connecting)
                    {
                        hosting = true;
                        (RelayServerData relay, string joinCode) = await Backend.HostRelayAsync(Needed - 1);
                        if (search != _search)
                        {
                            return;
                        }

                        Current = Phase.Connecting;
                        HostReady?.Invoke(relay, Needed);
                        await Backend.PublishCodeAsync(_lobby, joinCode);
                        Debug.Log("[online] hosting the match");
                    }
                    else if (step == QuickMatchStep.Join && Current != Phase.Connecting)
                    {
                        RelayServerData relay = await Backend.JoinRelayAsync(code);
                        if (search != _search)
                        {
                            return;
                        }

                        Current = Phase.Connecting;
                        JoinReady?.Invoke(relay, RoomPlan.SeatRankOf(read.Players, read.OwnerId, me));
                        Debug.Log("[online] joining the host");
                    }

                    // The owner keeps the lobby listed. While the lobby is not full, every so often each player looks
                    // for a fuller open lobby (ties: the older) and moves there, so players who opened lobbies at the
                    // same moment still meet, even one left alone in the oldest.
                    heartbeat += config.LobbyPollSeconds;
                    if (read.Owner && heartbeat >= config.LobbyHeartbeatSeconds)
                    {
                        heartbeat = 0f;
                        await Backend.HeartbeatAsync(_lobby);
                    }

                    merge = step == QuickMatchStep.WaitForPlayers ? merge + config.LobbyPollSeconds : 0f;
                    if (merge >= config.LobbyMergeSeconds)
                    {
                        merge = 0f;
                        IReadOnlyList<OpenLobby> open = await Backend.ListOpenAsync(NetProtocol.Version, map);
                        string fuller = search == _search ? QuickMatchPlan.Fuller(open, _lobby, read.Players.Count) : null;
                        if (fuller != null)
                        {
                            Debug.Log("[online] moving from lobby " + _lobby + " (" + read.Players.Count + ") to the fuller " + fuller);
                            string old = _lobby;
                            _lobby = null;
                            await Backend.LeaveAsync(old);
                            string moved = await Backend.MoveToAsync(fuller, NetProtocol.Version, map, Needed, name, score);
                            if (search != _search)
                            {
                                _ = LeaveQuietly(moved);
                                return;
                            }

                            _lobby = moved;
                            shown = -1;
                        }
                    }

                    await Task.Delay(Mathf.RoundToInt(config.LobbyPollSeconds * 1000f));
                }
            }
            catch (Exception error)
            {
                if (search != _search)
                {
                    return;
                }

                Debug.LogWarning("[online] the search failed: " + Describe(error));
                Fail(Failure.Online);
            }
        }

        void Fail(Failure failure)
        {
            Leave();
            LastFailure = failure;
            Failed?.Invoke();
        }

        // ---- online rooms (story 090)

        /// <summary>Starts reading the list of online rooms of <paramref name="size"/> seats, every few seconds.</summary>
        public void BrowseRooms(GameConfig config, int size)
        {
            Leave();
            int search = ++_search;
            LastFailure = Failure.None;
            _rooms.Clear();
            RoomsRead = false;
            RoomsRevision++;
            Current = Phase.SigningIn;
            _ = Browse(search, config, size);
        }

        async Task Browse(int search, GameConfig config, int size)
        {
            try
            {
                if (Backend == null)
                {
                    throw new InvalidOperationException("no online services");
                }

                Me = await Backend.SignInAsync();
                if (search != _search)
                {
                    return;
                }

                Current = Phase.Browsing;
                while (search == _search)
                {
                    IReadOnlyList<OnlineRoom> found = await Backend.ListRoomsAsync(NetProtocol.Version, size);
                    if (search != _search)
                    {
                        return;
                    }

                    List<OnlineRoom> listed = RoomPlan.Listed(found, size);
                    if (!RoomsRead || !SameRooms(listed, _rooms))
                    {
                        _rooms.Clear();
                        _rooms.AddRange(listed);
                        RoomsRead = true;
                        RoomsRevision++;
                    }

                    await Task.Delay(Mathf.RoundToInt(config.RoomListSeconds * 1000f));
                }
            }
            catch (Exception error)
            {
                if (search != _search)
                {
                    return;
                }

                Debug.LogWarning("[online] the room list failed: " + Describe(error));
                Fail(Failure.Online);
            }
        }

        static bool SameRooms(List<OnlineRoom> a, List<OnlineRoom> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }

            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Id != b[i].Id || a[i].Name != b[i].Name || a[i].Map != b[i].Map || a[i].Players != b[i].Players)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Opens an online room of <paramref name="size"/> seats on <paramref name="map"/> and sits in it.</summary>
        public void OpenRoom(GameConfig config, string name, int map, int size, int look)
        {
            StartRoom(config, null, name, map, size, look);
        }

        /// <summary>Takes a seat in a listed online room.</summary>
        public void JoinRoom(GameConfig config, string lobbyId, string name, int look)
        {
            StartRoom(config, lobbyId, name, -1, 0, look);
        }

        /// <summary>Says whether this machine's player is ready; ignored once the room's match is being reached.</summary>
        public void SetReady(bool ready)
        {
            if (_roomMode && !RoomStarting)
            {
                _wantReady = ready;
                ShowLocalReady();
            }
        }

        void StartRoom(GameConfig config, string lobbyId, string name, int map, int size, int look)
        {
            Leave();
            int search = ++_search;
            LastFailure = Failure.None;
            _roomMode = true;
            RoomOwner = string.Empty;
            RoomSize = size;
            RoomMap = map;
            Current = Phase.SigningIn;
            _ = RunRoom(search, config, lobbyId, name, map, size, look);
        }

        async Task RunRoom(int search, GameConfig config, string lobbyId, string name, int map, int size, int look)
        {
            try
            {
                if (Backend == null)
                {
                    throw new InvalidOperationException("no online services");
                }

                string me = await Backend.SignInAsync();
                if (search != _search)
                {
                    return;
                }

                Me = me;
                int score = DeviceScore.Of(DeviceFacts.OfThisMachine(), config.HostScoreWeights);
                string joined = lobbyId == null
                    ? await Backend.OpenRoomAsync(NetProtocol.Version, map, size, name, score, look)
                    : await Backend.JoinRoomAsync(lobbyId, name, score, look);
                if (search != _search)
                {
                    _ = LeaveQuietly(joined);
                    return;
                }

                _lobby = joined;
                Current = Phase.InRoom;
                Debug.Log("[online] in room " + _lobby + " with a hosting score of " + score);
                float heartbeat = 0f;
                int hostingFor = 0;
                bool closed = false;
                int shown = -1;
                while (search == _search)
                {
                    // A ready pressed since the last read goes out first, so the read that follows already has it.
                    if (_wantReady != _sentReady && !RoomStarting)
                    {
                        bool ready = _wantReady;
                        await Backend.SetReadyAsync(_lobby, ready);
                        if (search != _search)
                        {
                            return;
                        }

                        _sentReady = ready;
                    }

                    LobbyRead read = await Backend.ReadAsync(_lobby);
                    if (search != _search)
                    {
                        return;
                    }

                    _roomPlayers.Clear();
                    _roomPlayers.AddRange(read.Players);
                    RoomOwner = read.OwnerId ?? string.Empty;
                    RoomSize = read.Size;
                    RoomMap = read.Map;
                    ShowLocalReady();
                    if (read.Players.Count != shown)
                    {
                        shown = read.Players.Count;
                        Debug.Log("[online] room " + _lobby + ": " + shown + " of " + read.Size);
                    }

                    // Everyone ready: ready stops changing here, and the owner shuts the room to newcomers.
                    bool gathered = RoomPlan.ReadyToStart(read.Players);
                    _starting |= gathered && RoomPlan.IndexOf(read.Players, me) >= 0 && _sentReady;
                    if (gathered && read.Owner && !closed)
                    {
                        closed = true;
                        await Backend.CloseRoomAsync(_lobby);
                        if (search != _search)
                        {
                            return;
                        }
                    }

                    QuickMatchStep step = RoomPlan.Decide(read.Players, me, read.OwnerId, read.HostCode, out string code);
                    if (step == QuickMatchStep.Host && hostingFor == 0 && Current != Phase.Connecting)
                    {
                        hostingFor = read.Players.Count;
                        (RelayServerData relay, string joinCode) = await Backend.HostRelayAsync(hostingFor - 1);
                        if (search != _search)
                        {
                            return;
                        }

                        Current = Phase.Connecting;
                        HostReady?.Invoke(relay, hostingFor);
                        await Backend.PublishCodeAsync(_lobby, joinCode);
                        Debug.Log("[online] hosting the room's match for " + hostingFor);
                    }
                    else if (step == QuickMatchStep.Join && Current != Phase.Connecting)
                    {
                        RelayServerData relay = await Backend.JoinRelayAsync(code);
                        if (search != _search)
                        {
                            return;
                        }

                        Current = Phase.Connecting;
                        JoinReady?.Invoke(relay, RoomPlan.SeatRankOf(read.Players, read.OwnerId, me));
                        Debug.Log("[online] joining the room's host");
                    }
                    else if (hostingFor > 0 && RoomPlan.ReadyCount(read.Players) < hostingFor && RoomPlan.ReadyCount(read.Players) >= RoomPlan.MinimumPlayers)
                    {
                        // One of those the match was made for left the room, or took their ready back just as everyone
                        // was ready, before connecting: only the ready join, so begin without them.
                        hostingFor = RoomPlan.ReadyCount(read.Players);
                        HostPlayersChanged?.Invoke(hostingFor);
                    }

                    heartbeat += config.LobbyPollSeconds;
                    if (read.Owner && heartbeat >= config.LobbyHeartbeatSeconds)
                    {
                        heartbeat = 0f;
                        await Backend.HeartbeatAsync(_lobby);
                    }

                    await Task.Delay(Mathf.RoundToInt(config.LobbyPollSeconds * 1000f));
                }
            }
            catch (Exception error)
            {
                if (search != _search)
                {
                    return;
                }

                bool gone = error is RoomUnavailableException || error.InnerException is RoomUnavailableException;
                Debug.LogWarning("[online] the room failed: " + Describe(error));
                Fail(gone ? Failure.RoomGone : Failure.Online);
            }
        }

        /// <summary>This machine's seat shows what its player last pressed, before the room has heard it.</summary>
        void ShowLocalReady()
        {
            int mine = RoomPlan.IndexOf(_roomPlayers, Me);
            if (mine >= 0 && _roomPlayers[mine].Ready != _wantReady)
            {
                MatchPlayer me = _roomPlayers[mine];
                _roomPlayers[mine] = new MatchPlayer(me.Id, me.Score, me.Name, me.Look, _wantReady);
            }
        }
    }
}
