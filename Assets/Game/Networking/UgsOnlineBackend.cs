using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// A random match's online services from Unity Gaming Services (story 088): anonymous sign-in, Lobby to gather
    /// four players, Relay to carry their match. Needs the project linked to a Unity Cloud project with Lobby and
    /// Relay turned on. Online rooms (story 090) are lobbies too, told apart from random matches by their kind.
    /// </summary>
    public sealed class UgsOnlineBackend : IOnlineBackend
    {
        const string VersionKey = "v";
        const string MapKey = "m";
        const string NameKey = "name";
        const string ScoreKey = "score";
        const string CodeKey = "relay";
        const string LookKey = "look";
        const string ReadyKey = "ready";

        /// <summary>A lobby's kind (index S3): a random match's or an online room's, so neither is found as the other.</summary>
        const string KindKey = "k";
        const string QuickKind = "q";
        const string RoomKind = "r";

        /// <summary>A lobby's name when its owner gave none (the service needs one).</summary>
        const string UnnamedRoom = "room";
        const string Connection = "dtls";

        readonly string _profile;
        string _playerId;

        /// <param name="profile">A sign-in profile, so that several copies of the game on one machine are different players (tests).</param>
        public UgsOnlineBackend(string profile = null)
        {
            _profile = profile;
        }

        public async Task<string> SignInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();
                if (!string.IsNullOrEmpty(_profile))
                {
                    options.SetProfile(_profile);
                }

                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }

            _playerId = AuthenticationService.Instance.PlayerId;
            return _playerId;
        }

        Player Me(string name, int score, int look = 0)
        {
            return new Player(_playerId, data: new Dictionary<string, PlayerDataObject>
            {
                { NameKey, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, name) },
                { ScoreKey, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, score.ToString()) },
                { LookKey, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, look.ToString()) }
            });
        }

        static List<QueryFilter> Filters(ushort version, int map)
        {
            return new List<QueryFilter>
            {
                new QueryFilter(QueryFilter.FieldOptions.S1, version.ToString(), QueryFilter.OpOptions.EQ),
                new QueryFilter(QueryFilter.FieldOptions.S2, map.ToString(), QueryFilter.OpOptions.EQ),
                new QueryFilter(QueryFilter.FieldOptions.S3, QuickKind, QueryFilter.OpOptions.EQ),
                new QueryFilter(QueryFilter.FieldOptions.AvailableSlots, "0", QueryFilter.OpOptions.GT)
            };
        }

        static Dictionary<string, DataObject> LobbyData(ushort version, int map, string kind)
        {
            return new Dictionary<string, DataObject>
            {
                { VersionKey, new DataObject(DataObject.VisibilityOptions.Public, version.ToString(), DataObject.IndexOptions.S1) },
                { MapKey, new DataObject(DataObject.VisibilityOptions.Public, map.ToString(), DataObject.IndexOptions.S2) },
                { KindKey, new DataObject(DataObject.VisibilityOptions.Public, kind, DataObject.IndexOptions.S3) }
            };
        }

        public async Task<string> JoinOrOpenAsync(ushort version, int map, int size, string name, int score)
        {
            try
            {
                Lobby found = await Patiently(() => LobbyService.Instance.QuickJoinLobbyAsync(new QuickJoinLobbyOptions
                {
                    Filter = Filters(version, map),
                    Player = Me(name, score)
                }));
                return found.Id;
            }
            catch (LobbyServiceException error) when (error.Reason == LobbyExceptionReason.NoOpenLobbies)
            {
                Lobby made = await Patiently(() => LobbyService.Instance.CreateLobbyAsync("quick", size, new CreateLobbyOptions
                {
                    IsPrivate = false,
                    Player = Me(name, score),
                    Data = LobbyData(version, map, QuickKind)
                }));
                return made.Id;
            }
        }

        /// <summary>A lobby call, tried again a few times when the service says it was asked too often.</summary>
        static async Task<T> Patiently<T>(Func<Task<T>> call)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return await call();
                }
                catch (LobbyServiceException error) when (error.Reason == LobbyExceptionReason.RateLimited && attempt < 3)
                {
                    await Task.Delay(2000 * (attempt + 1));
                }
            }
        }

        public async Task<LobbyRead> ReadAsync(string lobbyId)
        {
            Lobby lobby;
            try
            {
                lobby = await Patiently(() => LobbyService.Instance.GetLobbyAsync(lobbyId));
            }
            catch (LobbyServiceException error) when (error.Reason == LobbyExceptionReason.LobbyNotFound)
            {
                throw new RoomUnavailableException("the lobby is gone", error);
            }

            var players = new List<MatchPlayer>();
            foreach (Player player in lobby.Players)
            {
                // A player's own data is that player's word: it names and dresses them, and says they are ready.
                // The code to the match is not read from it (security review 2026-12-05, finding 2).
                players.Add(new MatchPlayer(player.Id, ReadInt(player, ScoreKey), Read(player, NameKey), ReadInt(player, LookKey),
                    Read(player, ReadyKey) == "1"));
            }

            return new LobbyRead
            {
                Players = players,
                Owner = lobby.HostId == _playerId,
                OwnerId = lobby.HostId ?? string.Empty,
                HostCode = QuickMatchPlan.HostCode(Read(lobby, CodeKey), lobby.HostId),
                Size = lobby.MaxPlayers,
                Map = MapOf(lobby),
                Name = lobby.Name ?? string.Empty
            };
        }

        static int MapOf(Lobby lobby)
        {
            return lobby.Data != null && lobby.Data.TryGetValue(MapKey, out DataObject value) && int.TryParse(value.Value, out int map) ? map : 0;
        }

        static string Read(Lobby lobby, string key)
        {
            return lobby.Data != null && lobby.Data.TryGetValue(key, out DataObject value) ? value.Value ?? string.Empty : string.Empty;
        }

        static string Read(Player player, string key)
        {
            return player.Data != null && player.Data.TryGetValue(key, out PlayerDataObject value) ? value.Value ?? string.Empty : string.Empty;
        }

        static int ReadInt(Player player, string key)
        {
            return int.TryParse(Read(player, key), out int value) ? value : 0;
        }

        public async Task<IReadOnlyList<OpenLobby>> ListOpenAsync(ushort version, int map)
        {
            QueryResponse response = await Patiently(() => LobbyService.Instance.QueryLobbiesAsync(new QueryLobbiesOptions
            {
                Count = 25,
                Filters = Filters(version, map),
                Order = new List<QueryOrder> { new QueryOrder(true, QueryOrder.FieldOptions.Created) }
            }));
            var open = new List<OpenLobby>();
            foreach (Lobby lobby in response.Results)
            {
                open.Add(new OpenLobby(lobby.Id, lobby.MaxPlayers - lobby.AvailableSlots, lobby.Created));
            }

            return open;
        }

        public async Task<IReadOnlyList<OnlineRoom>> ListRoomsAsync(ushort version, int size)
        {
            QueryResponse response = await Patiently(() => LobbyService.Instance.QueryLobbiesAsync(new QueryLobbiesOptions
            {
                Count = 25,
                Filters = new List<QueryFilter>
                {
                    new QueryFilter(QueryFilter.FieldOptions.S1, version.ToString(), QueryFilter.OpOptions.EQ),
                    new QueryFilter(QueryFilter.FieldOptions.S3, RoomKind, QueryFilter.OpOptions.EQ),
                    new QueryFilter(QueryFilter.FieldOptions.MaxPlayers, size.ToString(), QueryFilter.OpOptions.EQ),
                    new QueryFilter(QueryFilter.FieldOptions.AvailableSlots, "0", QueryFilter.OpOptions.GT)
                },
                Order = new List<QueryOrder> { new QueryOrder(true, QueryOrder.FieldOptions.Created) }
            }));
            var rooms = new List<OnlineRoom>();
            foreach (Lobby lobby in response.Results)
            {
                // A room whose match is starting is shut to newcomers and not offered.
                if (!lobby.IsLocked)
                {
                    rooms.Add(new OnlineRoom(lobby.Id, lobby.Name, MapOf(lobby), lobby.MaxPlayers - lobby.AvailableSlots, lobby.MaxPlayers));
                }
            }

            return rooms;
        }

        public async Task<string> OpenRoomAsync(ushort version, int map, int size, string name, int score, int look)
        {
            Lobby made = await Patiently(() => LobbyService.Instance.CreateLobbyAsync(string.IsNullOrEmpty(name) ? UnnamedRoom : name, size, new CreateLobbyOptions
            {
                IsPrivate = false,
                Player = Me(name, score, look),
                Data = LobbyData(version, map, RoomKind)
            }));
            return made.Id;
        }

        public async Task<string> JoinRoomAsync(string lobbyId, string name, int score, int look)
        {
            try
            {
                Lobby joined = await Patiently(() => LobbyService.Instance.JoinLobbyByIdAsync(lobbyId, new JoinLobbyByIdOptions { Player = Me(name, score, look) }));
                return joined.Id;
            }
            catch (LobbyServiceException error) when (error.Reason == LobbyExceptionReason.LobbyFull || error.Reason == LobbyExceptionReason.LobbyNotFound
                || error.Reason == LobbyExceptionReason.LobbyLocked)
            {
                throw new RoomUnavailableException("the room cannot be joined: " + error.Reason, error);
            }
        }

        public Task SetReadyAsync(string lobbyId, bool ready)
        {
            return LobbyService.Instance.UpdatePlayerAsync(lobbyId, _playerId, new UpdatePlayerOptions
            {
                Data = new Dictionary<string, PlayerDataObject>
                {
                    { ReadyKey, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, ready ? "1" : "0") }
                }
            });
        }

        public Task CloseRoomAsync(string lobbyId)
        {
            return LobbyService.Instance.UpdateLobbyAsync(lobbyId, new UpdateLobbyOptions { IsLocked = true });
        }

        public async Task<string> MoveToAsync(string lobbyId, ushort version, int map, int size, string name, int score)
        {
            try
            {
                Lobby joined = await Patiently(() => LobbyService.Instance.JoinLobbyByIdAsync(lobbyId, new JoinLobbyByIdOptions { Player = Me(name, score) }));
                return joined.Id;
            }
            catch (LobbyServiceException error) when (error.Reason == LobbyExceptionReason.LobbyFull || error.Reason == LobbyExceptionReason.LobbyNotFound)
            {
                return await JoinOrOpenAsync(version, map, size, name, score);
            }
        }

        public Task HeartbeatAsync(string lobbyId)
        {
            return LobbyService.Instance.SendHeartbeatPingAsync(lobbyId);
        }

        public Task PublishCodeAsync(string lobbyId, string code)
        {
            // Into the lobby's own data, which the service lets only the lobby's owner write, with the writer's id
            // before it: a code left by an owner who has gone is then no longer taken for the match.
            return LobbyService.Instance.UpdateLobbyAsync(lobbyId, new UpdateLobbyOptions
            {
                Data = new Dictionary<string, DataObject>
                {
                    { CodeKey, new DataObject(DataObject.VisibilityOptions.Member, QuickMatchPlan.WriteHostCode(_playerId, code)) }
                }
            });
        }

        public Task LeaveAsync(string lobbyId)
        {
            return LobbyService.Instance.RemovePlayerAsync(lobbyId, _playerId);
        }

        public async Task<(RelayServerData Relay, string Code)> HostRelayAsync(int guests)
        {
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(guests);
            string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            return (allocation.ToRelayServerData(Connection), code);
        }

        public async Task<RelayServerData> JoinRelayAsync(string code)
        {
            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(code);
            return allocation.ToRelayServerData(Connection);
        }
    }
}
