#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SkylineSquabble.App;
using SkylineSquabble.Networking;
using SkylineSquabble.UI;
using Unity.Networking.Transport.Relay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 090: the battle modes list online rooms (Unity Lobby) instead of rooms on the same network, and one
    /// device takes one seat. "room-host" and "room-join" are two players on this machine, each signed in with its
    /// own "--ugsProfile"; "rooms-stand-in" plays the room list and a room against a stand-in for the services;
    /// "same-device-host" and "same-device-client" are two copies that present the same "--deviceKey"; "room-quit" is
    /// closed with its room open while "room-quit-check" watches the list.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string RoomHostName = "Momo";
        const string RoomGuestName = "Lulu";

        // The dispatch's old hook keeps its name: it held the same-network rooms before story 090.
        partial void SelectLan(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "room-host": routine = RoomHostScenario(); break;
                case "room-join": routine = RoomJoinScenario(); break;
                case "room3-host": routine = RoomOfThreeScenario(true); break;
                case "room3-join": routine = RoomOfThreeScenario(false); break;
                case "rooms-stand-in": routine = RoomsStandInScenario(); break;
                case "same-device-host": routine = SameDeviceHostScenario(); break;
                case "same-device-client": routine = SameDeviceClientScenario(); break;
                case "room-quit": routine = RoomQuitScenario(); break;
                case "room-quit-check": routine = RoomQuitCheckScenario(); break;
            }
        }

        /// <summary>
        /// Joins the room at "--join", or on this PC. No screen takes an address since story 035, and the game has
        /// no address play at all since story 090: the test build keeps it so the network tests reach one room.
        /// </summary>
        IEnumerator JoinByAddress()
        {
            Flow.JoinOnline(Arg("--join") ?? "127.0.0.1");
            yield return null;
        }

        /// <summary>Opens the room list of a two-player battle from home, as a player does.</summary>
        IEnumerator OpenRoomList(MenuMode mode = MenuMode.Versus2)
        {
            Ui.SelectModeForTesting(mode);
            yield return null;
            yield return ClickButton("Btn_Play");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "room list open");
        }

        /// <summary>Opens an online room named after this player and starts the match once the other is in and both are ready.</summary>
        IEnumerator RoomHostScenario()
        {
            Flow.Settings.PlayerName = Arg("--name") ?? RoomHostName;
            yield return WaitSeconds(1.5f);
            yield return OpenRoomList();
            yield return WaitUntil(() => Flow.RoomsRead || Flow.State != AppState.FindingRooms, 30f, "signed in and the rooms read");
            Check(Flow.State == AppState.FindingRooms && Flow.RoomsRead, "the online room list was read: " + Flow.Notice);

            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == 1, 20f, "the room open online");
            yield return WaitSeconds(0.3f);
            Check(Flow.State == AppState.Room, "the room is open: " + Flow.Notice);
            Check(IsShown("Lobby_Host0") && IsShown("Lobby_You0"), "the one who opened it sits first, with the room's tag and the \"me\" tag");
            Check(IsShown("Lobby_Listed") && UiText("Lobby_Listed") == Strings.WaitingListed, "the room says it is on the list: " + UiText("Lobby_Listed"));
            CheckUiFitsScreen("online room, waiting");
            yield return Screenshot("01-room-open");

            yield return WaitUntil(() => Flow.State != AppState.Room || Flow.Matchmaker.RoomPlayers.Count == 2, 120f, "the second player sits down");
            yield return WaitSeconds(0.5f);
            Check(UiText("Lobby_Name1") == (Arg("--guest") ?? RoomGuestName), "the guest's name is on the second seat: " + UiText("Lobby_Name1"));
            Check(!IsShown("Lobby_Listed"), "a full room no longer says it is listed");
            yield return Screenshot("03-host-sees-the-guest");

            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting || Flow.State == AppState.Menu, 120f, "both ready and the match begun");
            Check(IsFighting && Flow.Session != null && Flow.Session.PresentCount == 2, "the two play: " + Flow.Notice);
            Check(PlaysAgainst(Arg("--guest") ?? RoomGuestName), "the match is against the guest");
            Log("[rooms] this machine " + (Flow.Session != null && Flow.Session.IsServer ? "hosts" : "joined") + ", seat " + View.LocalSlot);
            yield return WaitSeconds(1f);
            yield return Screenshot("05-host-plays-seat" + View.LocalSlot);
            yield return WaitSeconds(8f);
        }

        /// <summary>Finds the room "room-host" opened in the online list, takes its free seat, and plays once both are ready.</summary>
        IEnumerator RoomJoinScenario()
        {
            string host = Arg("--host") ?? RoomHostName;
            Flow.Settings.PlayerName = Arg("--name") ?? RoomGuestName;
            yield return WaitSeconds(1.5f);
            yield return OpenRoomList();
            yield return WaitUntil(() => RoomRowOf(host) >= 0 || Flow.State != AppState.FindingRooms, 90f, "the open room listed");
            yield return WaitSeconds(0.5f);
            int row = RoomRowOf(host);
            Check(row >= 0, "the room is listed under its maker's name: " + Flow.Notice);
            Check(row >= 0 && UiText("Btn_Room" + row + "/Count") == "1/2", "the row counts one of two: " + (row >= 0 ? UiText("Btn_Room" + row + "/Count") : "-"));
            Check(UiText("Rooms_Mode") == MenuModes.NameOf(MenuMode.Versus2), "the list says which battle's rooms these are: " + UiText("Rooms_Mode"));
            CheckUiFitsScreen("online room list with a room");
            yield return Screenshot("02-room-listed");

            yield return ClickButton("Btn_Room" + Mathf.Max(row, 0));
            yield return WaitUntil(() => (Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == 2) || Flow.State == AppState.Menu, 20f, "in the room");
            yield return WaitSeconds(0.5f);
            Check(Flow.State == AppState.Room, "a seat was taken: " + Flow.Notice);
            Check(IsShown("Lobby_Host0") && !IsShown("Lobby_Host1") && IsShown("Lobby_You1") && !IsShown("Lobby_You0"), "the room's tag on its maker, the \"me\" tag on this player");
            Check(UiText("Lobby_Name0") == host, "its maker sits first: " + UiText("Lobby_Name0"));
            CheckUiFitsScreen("online room, both in");
            yield return Screenshot("03-guest-in-the-room");

            yield return ClickButton("Btn_Ready");
            yield return WaitSeconds(0.3f);
            Check(Flow.LocalReady, "ready is said in the room");
            yield return WaitUntil(() => IsFighting || Flow.State == AppState.Menu, 120f, "both ready and the match begun");
            Check(IsFighting && Flow.Session != null && Flow.Session.PresentCount == 2, "the two play: " + Flow.Notice);
            Check(PlaysAgainst(host), "the match is against the room's maker");
            yield return Screenshot("04-guest-plays-seat" + View.LocalSlot);

            // Once its match has begun the room is shut, so nobody else finds it on the list.
            Task<IReadOnlyList<OnlineRoom>> listing = Flow.Matchmaker.Backend.ListRoomsAsync(NetProtocol.Version, 2);
            yield return WaitUntil(() => listing.IsCompleted, 20f, "the rooms read again");
            bool stillListed = false;
            if (listing.Status == TaskStatus.RanToCompletion)
            {
                foreach (OnlineRoom room in listing.Result)
                {
                    stillListed |= room.Name == host;
                }
            }

            Check(listing.Status == TaskStatus.RanToCompletion && !stillListed, "the room left the list once its match began");
            yield return WaitSeconds(6f);
        }

        /// <summary>
        /// The menu's notice sits on its sign: the alert mark stands clear of the first letter, and the last letter
        /// is on the sign (the sign was measured at the text's built size, not the larger size it is drawn at).
        /// </summary>
        void CheckNoticeSign()
        {
            Text notice = GameObject.Find("Menu_Notice").GetComponent<Text>();
            RectTransform plate = GameObject.Find("MenuNoticePlate").GetComponent<RectTransform>();
            var corners = new Vector3[4];
            ((RectTransform)plate.Find("Alert")).GetWorldCorners(corners);
            float markRight = corners[2].x;
            plate.GetWorldCorners(corners);
            float plateRight = corners[2].x;
            TextGenerator drawn = notice.cachedTextGenerator;
            if (drawn.characterCount == 0)
            {
                Check(false, "the notice has been drawn");
                return;
            }

            UICharInfo first = drawn.characters[0];
            UICharInfo last = drawn.characters[drawn.characterCount - 1];
            float firstLeft = notice.rectTransform.TransformPoint(new Vector3(first.cursorPos.x / notice.pixelsPerUnit, 0f, 0f)).x;
            float lastRight = notice.rectTransform.TransformPoint(new Vector3((last.cursorPos.x + last.charWidth) / notice.pixelsPerUnit, 0f, 0f)).x;
            Check(firstLeft >= markRight - 1f && lastRight <= plateRight + 1f,
                "the notice's words stand on its sign, clear of the alert mark: mark to " + markRight.ToString("F0") + ", words " + firstLeft.ToString("F0") + " to " + lastRight.ToString("F0") + ", sign to " + plateRight.ToString("F0"));
        }

        /// <summary>The right edge, on the screen, of the last letter <paramref name="text"/> drew; NaN when it drew none.</summary>
        static float DrawnRight(Text text)
        {
            TextGenerator drawn = text.cachedTextGenerator;
            if (drawn.characterCount == 0)
            {
                return float.NaN;
            }

            float right = float.MinValue;
            foreach (UICharInfo letter in drawn.characters)
            {
                right = Mathf.Max(right, letter.cursorPos.x + letter.charWidth);
            }

            return text.rectTransform.TransformPoint(new Vector3(right / text.pixelsPerUnit, 0f, 0f)).x;
        }

        /// <summary>
        /// What is placed after a name (a tag, a star) keeps at least <paramref name="gap"/> (in the layout's units)
        /// from the name's last drawn letter: the name used to be measured at the size it was built, not the larger
        /// size it is drawn at, and what followed it crowded or covered its end (story 090).
        /// </summary>
        void CheckClearOfName(string nameObject, string afterObject, float gap, string label)
        {
            GameObject name = GameObject.Find(nameObject);
            GameObject after = GameObject.Find(afterObject);
            if (name == null || after == null)
            {
                Check(false, label + ": " + nameObject + " and " + afterObject + " are shown");
                return;
            }

            var corners = new Vector3[4];
            after.GetComponent<RectTransform>().GetWorldCorners(corners);
            Text text = name.GetComponent<Text>();
            float nameRight = DrawnRight(text);
            float least = gap * text.canvas.scaleFactor;
            Check(!float.IsNaN(nameRight) && corners[0].x - nameRight >= least,
                label + ": the name is drawn to " + nameRight.ToString("F0") + ", what follows it starts at " + corners[0].x.ToString("F0") + " (at least " + least.ToString("F1") + " apart)");
        }

        /// <summary>The row whose room was opened by <paramref name="name"/>, or -1.</summary>
        int RoomRowOf(string name)
        {
            IReadOnlyList<OnlineRoom> rooms = Flow.Rooms;
            for (int i = 0; i < rooms.Count && i < GameUI.RoomRows; i++)
            {
                if (rooms[i].Name == name && IsShown("Btn_Room" + i) && ButtonText("Btn_Room" + i).StartsWith(name))
                {
                    return i;
                }
            }

            return -1;
        }

        bool PlaysAgainst(string name)
        {
            for (int slot = 0; Flow.Session != null && slot < Flow.Session.PlayerCount; slot++)
            {
                if (slot != View.LocalSlot && Flow.DisplayName(slot) == name)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The room list and a room against a stand-in for the services: an empty list says so; a row shows its
        /// maker's name as text and its count; a room gone meanwhile sends the player home with a notice; in a room
        /// the seats show who made it, who is this player and who is ready; leaving leaves the lobby.
        /// </summary>
        IEnumerator RoomsStandInScenario()
        {
            yield return WaitSeconds(1.5f);
            IOnlineBackend services = Flow.Matchmaker.Backend;
            var standIn = new StandInRooms { Empty = true };
            Flow.Matchmaker.Backend = standIn;

            // No room open: the list says so, rather than looking for ever.
            yield return OpenRoomList();
            yield return WaitUntil(() => Flow.RoomsRead, 10f, "the empty list read");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Rooms_Status") && UiText("Rooms_Status") == Strings.RoomsNone, "an empty list says there are no rooms: " + UiText("Rooms_Status"));
            for (int i = 0; i < GameUI.RoomRows; i++)
            {
                Check(!IsShown("Btn_Room" + i), "row " + i + " is hidden");
            }

            CheckUiFitsScreen("empty online room list");
            yield return Screenshot("06-no-rooms");
            yield return PulseKey(Key.Escape);
            yield return WaitUntil(() => Flow.State == AppState.Menu, 3f, "Esc closes the room list");
            Check(Flow.Matchmaker.Current == OnlineMatchmaker.Phase.Idle && string.IsNullOrEmpty(Flow.Notice), "closing the list stops reading it, with no complaint");

            // Three rooms: one by Momo, one whose maker typed markup, one that is gone by the time it is pressed.
            standIn.Empty = false;
            yield return OpenRoomList();
            yield return WaitUntil(() => Flow.Rooms.Count == 3, 10f, "three rooms listed");
            yield return WaitSeconds(0.3f);
            Check(ButtonText("Btn_Room0") == RoomHostName && UiText("Btn_Room0/Count") == "1/2", "a row is its maker's name and one of two: " + ButtonText("Btn_Room0") + " " + UiText("Btn_Room0/Count"));
            Check(ButtonText("Btn_Room1") == NetProtocol.SanitizeName(StandInRooms.MarkupName), "a maker's name is shown as typed, never as markup: " + ButtonText("Btn_Room1"));
            Check(!IsShown("Rooms_Status"), "no status line over the rows");
            CheckUiFitsScreen("online room list with rooms");
            yield return Screenshot("07-rooms-listed");

            yield return ClickButton("Btn_Room2");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 10f, "home after the room was gone");
            Check(Flow.Notice == Strings.NoticeRoomGone, "a room gone meanwhile says so at home: " + Flow.Notice);
            yield return WaitSeconds(0.3f);
            CheckNoticeSign();
            yield return Screenshot("08-room-gone");

            // Momo's room: Momo is in and not ready; this player sits second.
            yield return OpenRoomList();
            yield return WaitUntil(() => Flow.Rooms.Count == 3, 10f, "three rooms listed again");
            yield return ClickButton("Btn_Room0");
            yield return WaitUntil(() => Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == 2, 10f, "in Momo's room");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Lobby_Host0") && IsShown("Lobby_You1") && UiText("Lobby_Name0") == RoomHostName, "Momo's tag on Momo's seat, \"me\" on this one");
            Check(IsShown("Lobby_Waiting0") && IsShown("Lobby_Waiting1"), "nobody is ready yet");
            CheckUiFitsScreen("online room of a stand-in");
            yield return Screenshot("09-in-a-room");

            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => standIn.Ready, 10f, "ready said in the room");
            yield return WaitUntil(() => IsShown("Lobby_ReadyTag1"), 10f, "this player's seat shows ready");
            Check(IsShown("Lobby_ReadyTag1") && IsShown("Lobby_Waiting0"), "this player is ready and Momo still waits");
            Check(Flow.State == AppState.Room, "one ready of two does not start the match");
            yield return Screenshot("10-ready");

            yield return ClickButton("Btn_LobbyLeave");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 5f, "home after leaving the room");
            yield return WaitUntil(() => standIn.Left > 0, 5f, "the lobby left");
            Check(standIn.Left == 1 && string.IsNullOrEmpty(Flow.Notice), "leaving left the room once, with no complaint: " + standIn.Left);
            Flow.Matchmaker.Backend = services;
            yield return WaitSeconds(0.5f);
        }

        /// <summary>A room opened by address whose only other window is on the same device: nobody gets the seat.</summary>
        IEnumerator SameDeviceHostScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "room open");
            float linger = float.TryParse(Arg("--linger"), out float parsed) ? parsed : 15f;
            yield return WaitSeconds(linger);
            Check(Flow.State == AppState.Lobby && Flow.Session != null && Flow.Session.PresentCount == 1, "the second window of this device got no seat: " + (Flow.Session != null ? Flow.Session.PresentCount : 0));
            yield return Screenshot("11-host-alone");
            yield return ClickButton("Btn_LobbyLeave");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 5f, "host back at the menu");
        }

        /// <summary>Joins a room this device already sits in and is turned away with a notice.</summary>
        IEnumerator SameDeviceClientScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => Flow.State == AppState.Menu && Flow.Notice.Length > 0, 20f, "turned away");
            Check(Flow.Notice == Strings.NoticeSameDevice, "the notice says this device is already in: " + Flow.Notice);
            yield return WaitSeconds(0.5f);
            yield return Screenshot("12-same-device-notice");
        }

        const string QuitterName = "Byebye";

        /// <summary>Lobby drops a room whose owner stopped its keep-alive after 30 s: the room must go well before that.</summary>
        const float RoomGoneSeconds = 10f;

        string QuitSeenMarker => Path.Combine(_evidenceDirectory ?? "Logs", "room-quit-seen.txt");
        string QuitMarker => Path.Combine(_evidenceDirectory ?? "Logs", "room-quit.txt");

        /// <summary>
        /// Opens an online room and, once the other copy has seen it listed, ends: the game is then closed with its
        /// room open, as a player closes the window. Closing leaves the lobby first, so the room goes with the game.
        /// </summary>
        IEnumerator RoomQuitScenario()
        {
            File.Delete(QuitSeenMarker);
            File.Delete(QuitMarker);
            Flow.Settings.PlayerName = QuitterName;
            yield return WaitSeconds(1.5f);
            yield return OpenRoomList();
            yield return WaitUntil(() => Flow.RoomsRead || Flow.State != AppState.FindingRooms, 30f, "signed in and the rooms read");
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == 1, 20f, "the room open online");
            Check(Flow.State == AppState.Room && Flow.Matchmaker.InLobby, "the room is open online: " + Flow.Notice);
            yield return WaitUntil(() => File.Exists(QuitSeenMarker), 90f, "the other copy sees the room");
            File.WriteAllText(QuitMarker, QuitterName);
            Log("closing the game with its room open");
        }

        /// <summary>Sees the room of "room-quit" listed, and then gone within a few seconds of that game closing.</summary>
        IEnumerator RoomQuitCheckScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return OpenRoomList();
            yield return WaitUntil(() => RoomRowOf(QuitterName) >= 0 || Flow.State != AppState.FindingRooms, 90f, "the room listed");
            Check(RoomRowOf(QuitterName) >= 0, "the room of the game about to close is listed: " + Flow.Notice);
            yield return Screenshot("13-room-before-its-game-closes");
            File.WriteAllText(QuitSeenMarker, QuitterName);

            yield return WaitUntil(() => File.Exists(QuitMarker), 60f, "the other game closing");
            float closed = Time.realtimeSinceStartup;
            bool listed = true;
            while (listed && Time.realtimeSinceStartup - closed < RoomGoneSeconds)
            {
                yield return WaitSeconds(2f);
                Task<IReadOnlyList<OnlineRoom>> listing = Flow.Matchmaker.Backend.ListRoomsAsync(NetProtocol.Version, 2);
                yield return WaitUntil(() => listing.IsCompleted, 20f, "the rooms read again");
                listed = listing.Status != TaskStatus.RanToCompletion;
                if (listing.Status == TaskStatus.RanToCompletion)
                {
                    foreach (OnlineRoom room in listing.Result)
                    {
                        listed |= room.Name == QuitterName;
                    }
                }
            }

            Check(!listed, "the room left the list within " + RoomGoneSeconds + " s of its game closing, not when Lobby drops it");
            yield return WaitSeconds(Flow.Config.RoomListSeconds + 1f);
            Check(RoomRowOf(QuitterName) < 0, "the list on screen no longer shows it");
            yield return Screenshot("14-room-gone-with-its-game");
        }

        /// <summary>
        /// A stand-in for the online services' rooms: Momo's room, one whose maker typed markup, and one that is gone
        /// when it is joined. In Momo's room Momo is in and never ready, so nothing starts.
        /// </summary>
        sealed class StandInRooms : IOnlineBackend
        {
            public const string MarkupName = "<b>Bo</b>";

            public bool Empty { get; set; }

            /// <summary>The list is never answered, so the screen keeps looking.</summary>
            public bool Silent { get; set; }

            public bool Ready { get; private set; }

            public int Left { get; private set; }

            public Task<string> SignInAsync() => Task.FromResult("me");

            public Task<IReadOnlyList<OnlineRoom>> ListRoomsAsync(ushort version, int size)
            {
                if (Silent)
                {
                    return new TaskCompletionSource<IReadOnlyList<OnlineRoom>>().Task;
                }

                IReadOnlyList<OnlineRoom> rooms = Empty
                    ? new OnlineRoom[0]
                    : new[] { new OnlineRoom("momo", RoomHostName, 0, 1, size), new OnlineRoom("markup", MarkupName, 0, 1, size), new OnlineRoom("gone", "Gone", 0, 1, size) };
                return Task.FromResult(rooms);
            }

            public Task<string> JoinRoomAsync(string lobbyId, string name, int score, int look)
            {
                if (lobbyId == "gone")
                {
                    throw new RoomUnavailableException("the stand-in's room has gone");
                }

                Ready = false;
                return Task.FromResult(lobbyId);
            }

            public Task<LobbyRead> ReadAsync(string lobbyId)
            {
                var players = new List<MatchPlayer>
                {
                    new MatchPlayer("momo", 40, RoomHostName, 0, false),
                    new MatchPlayer("me", 50, "Me", 0, Ready)
                };
                return Task.FromResult(new LobbyRead { Players = players, Owner = false, OwnerId = "momo", Size = 2, Map = 0, Name = RoomHostName });
            }

            public Task SetReadyAsync(string lobbyId, bool ready)
            {
                Ready = ready;
                return Task.CompletedTask;
            }

            public Task LeaveAsync(string lobbyId)
            {
                Left++;
                return Task.CompletedTask;
            }

            public Task<string> OpenRoomAsync(ushort version, int map, int size, string name, int score, int look) => Task.FromResult("mine");

            public Task CloseRoomAsync(string lobbyId) => Task.CompletedTask;

            public Task<string> JoinOrOpenAsync(ushort version, int map, int size, string name, int score) => Task.FromResult("lobby");

            public Task<IReadOnlyList<OpenLobby>> ListOpenAsync(ushort version, int map) => Task.FromResult<IReadOnlyList<OpenLobby>>(new OpenLobby[0]);

            public Task<string> MoveToAsync(string lobbyId, ushort version, int map, int size, string name, int score) => Task.FromResult(lobbyId);

            public Task HeartbeatAsync(string lobbyId) => Task.CompletedTask;

            public Task PublishCodeAsync(string lobbyId, string code) => Task.CompletedTask;

            public Task<(RelayServerData Relay, string Code)> HostRelayAsync(int guests) => throw new System.NotSupportedException("the stand-in's rooms never start");

            public Task<RelayServerData> JoinRelayAsync(string code) => throw new System.NotSupportedException("the stand-in's rooms never start");
        }
    }
}
#endif
