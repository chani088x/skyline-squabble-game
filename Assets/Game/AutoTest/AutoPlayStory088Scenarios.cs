#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Networking;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 088: the online random match. The modes have an online card (its Blender picture, "무작위 4인");
    /// choosing it and pressing play opens the matching screen, which signs in and looks for three others. Where
    /// the online services cannot be reached (the project not yet linked to Unity Cloud, or no internet), the
    /// search gives up and the menu says so.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        IEnumerator OnlineOfflineScenario()
        {
            yield return WaitSeconds(1.5f);

            // The online card in the middle of the modes.
            Ui.SelectModeForTesting(MenuMode.Online);
            yield return null;
            Check(Ui.SelectedMode == MenuMode.Online, "the online mode is chosen");
            yield return ClickButton("Btn_ModeChip");
            yield return WaitSeconds(0.8f);
            GameObject card = MenuFind("Mode_" + MenuMode.Online);
            Check(card != null && card.activeInHierarchy, "the modes have an online card");
            Check(UiArt.Get("modes/online") != null, "the online card has its picture");
            Check(UiText("Mode_OnlineLine") == Strings.RandomFour, "the card says what it is: " + UiText("Mode_OnlineLine"));
            yield return Screenshot("01-online-card");
            yield return ClickButton("Btn_ModeSelect");
            yield return WaitSeconds(0.5f);

            // Play with a stand-in for the services, whose lobby fills one by one up to three: the matching screen
            // counts them, and cancel leaves the lobby and goes home.
            Check(Flow.Matchmaker != null, "the game has its online matchmaker");
            IOnlineBackend services = Flow.Matchmaker.Backend;
            var standIn = new StandInOnline();
            Flow.Matchmaker.Backend = standIn;
            yield return ClickButton("Btn_Play");
            yield return WaitUntil(() => Flow.State == AppState.Matching, 3f, "the matching screen");
            yield return WaitUntil(() => Flow.Matchmaker.Players >= 2, 10f, "a second player in the lobby");
            yield return null;
            Check(IsShown("Matching") && UiText("Matching_Line") == string.Format(Strings.MatchingFormat, 2, 4), "the matching screen counts the players: " + UiText("Matching_Line"));
            yield return Screenshot("02-matching");
            yield return ClickButton("Btn_CancelMatch");
            yield return WaitSeconds(0.3f);
            Check(Flow.State == AppState.Menu && Flow.Notice.Length == 0 && Flow.Matchmaker.Current == OnlineMatchmaker.Phase.Idle, "cancel goes home");
            Check(standIn.Left == 1, "cancel left the lobby: " + standIn.Left);

            // The services unreachable: the search gives up and the menu says so. A stand-in that cannot sign in
            // plays the part, since the real services have been reachable since the project was linked (story 088).
            Flow.Matchmaker.Backend = new StandInOnline { Unreachable = true };
            bool sawMatching = false;
            System.Action watch = () => sawMatching |= Flow.State == AppState.Matching;
            Flow.Changed += watch;
            yield return ClickButton("Btn_Play");
            yield return WaitUntil(() => sawMatching && Flow.State != AppState.Matching, 40f, "the search ends");
            Flow.Changed -= watch;
            Log("[online] after the search: " + Flow.State + " '" + Flow.Notice + "', matchmaker " + Flow.Matchmaker.Current);
            Check(Flow.State == AppState.Menu && Flow.Notice == Strings.NoticeOnlineFailed, "unreachable, the search gives up and the menu says so");
            Check(Flow.Matchmaker.Current == OnlineMatchmaker.Phase.Idle && Flow.Session == null, "nothing is left running");
            yield return WaitSeconds(0.4f);
            yield return Screenshot("03-offline-notice");
            Flow.Matchmaker.Backend = services;
        }

        /// <summary>A stand-in for the online services: its lobby fills one by one up to three, and never to four.</summary>
        sealed class StandInOnline : IOnlineBackend
        {
            int _reads;

            public int Left { get; private set; }

            /// <summary>Signing in fails, as it does with no network.</summary>
            public bool Unreachable { get; set; }

            public System.Threading.Tasks.Task<string> SignInAsync() => Unreachable
                ? System.Threading.Tasks.Task.FromException<string>(new System.Net.Http.HttpRequestException("the stand-in has no network"))
                : System.Threading.Tasks.Task.FromResult("me");

            public System.Threading.Tasks.Task<string> JoinOrOpenAsync(ushort version, int map, int size, string name, int score)
                => System.Threading.Tasks.Task.FromResult("lobby");

            public System.Threading.Tasks.Task<LobbyRead> ReadAsync(string lobbyId)
            {
                _reads++;
                var players = new System.Collections.Generic.List<MatchPlayer> { new MatchPlayer("me", 50) };
                for (int i = 1; i < Mathf.Min(_reads, 3); i++)
                {
                    players.Add(new MatchPlayer("other" + i, 40));
                }

                return System.Threading.Tasks.Task.FromResult(new LobbyRead { Players = players, Owner = true });
            }

            public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<OpenLobby>> ListOpenAsync(ushort version, int map)
                => System.Threading.Tasks.Task.FromResult<System.Collections.Generic.IReadOnlyList<OpenLobby>>(new OpenLobby[0]);

            public System.Threading.Tasks.Task<string> MoveToAsync(string lobbyId, ushort version, int map, int size, string name, int score)
                => System.Threading.Tasks.Task.FromResult(lobbyId);

            public System.Threading.Tasks.Task HeartbeatAsync(string lobbyId) => System.Threading.Tasks.Task.CompletedTask;

            public System.Threading.Tasks.Task PublishCodeAsync(string lobbyId, string code) => System.Threading.Tasks.Task.CompletedTask;

            public System.Threading.Tasks.Task LeaveAsync(string lobbyId)
            {
                Left++;
                return System.Threading.Tasks.Task.CompletedTask;
            }

            public System.Threading.Tasks.Task<(Unity.Networking.Transport.Relay.RelayServerData Relay, string Code)> HostRelayAsync(int guests)
                => throw new System.NotSupportedException("the stand-in never fills to four");

            public System.Threading.Tasks.Task<Unity.Networking.Transport.Relay.RelayServerData> JoinRelayAsync(string code)
                => throw new System.NotSupportedException("the stand-in never fills to four");

            public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<OnlineRoom>> ListRoomsAsync(ushort version, int size)
                => System.Threading.Tasks.Task.FromResult<System.Collections.Generic.IReadOnlyList<OnlineRoom>>(new OnlineRoom[0]);

            public System.Threading.Tasks.Task<string> OpenRoomAsync(ushort version, int map, int size, string name, int score, int look)
                => System.Threading.Tasks.Task.FromResult("room");

            public System.Threading.Tasks.Task<string> JoinRoomAsync(string lobbyId, string name, int score, int look)
                => System.Threading.Tasks.Task.FromResult(lobbyId);

            public System.Threading.Tasks.Task SetReadyAsync(string lobbyId, bool ready) => System.Threading.Tasks.Task.CompletedTask;

            public System.Threading.Tasks.Task CloseRoomAsync(string lobbyId) => System.Threading.Tasks.Task.CompletedTask;
        }

        /// <summary>
        /// One of four players of a random match on this machine (each started with its own "--ugsProfile"): finds
        /// the other three online, and the four play. Needs the project linked to Unity Cloud with Lobby and Relay on.
        /// </summary>
        IEnumerator QuickMatchScenario()
        {
            yield return WaitSeconds(1.5f);
            Ui.SelectModeForTesting(MenuMode.Online);
            yield return null;
            yield return ClickButton("Btn_Play");
            yield return WaitUntil(() => Flow.State == AppState.Matching, 3f, "the matching screen");
            yield return WaitUntil(() => Flow.Matchmaker.Current == OnlineMatchmaker.Phase.Waiting || Flow.State == AppState.Menu, 30f, "signed in and in a lobby");
            Check(Flow.State == AppState.Matching, "signed in and waiting in a lobby: " + Flow.Notice);
            yield return Screenshot("04-waiting-" + Flow.Matchmaker.Players);
            yield return WaitUntil(() => IsFighting || Flow.State == AppState.Menu, 120f, "four found and the match begun");
            Check(IsFighting && Flow.Session != null && Flow.Session.QuickMatch, "the random match is being played");
            Check(Flow.Session != null && Flow.Session.PresentCount == 4 && Flow.Session.PlayerCount == 4, "four play: " + (Flow.Session != null ? Flow.Session.PresentCount : 0));
            Log("[online] this machine " + (Flow.Session != null && Flow.Session.IsServer ? "hosts" : "joined") + ", seat " + View.LocalSlot);
            yield return WaitSeconds(3f);
            yield return Screenshot("05-four-play-seat" + View.LocalSlot);
            yield return WaitSeconds(6f);
        }
    }
}
#endif
