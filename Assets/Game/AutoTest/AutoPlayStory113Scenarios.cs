#if AUTOTEST
using System.Collections;
using System.Globalization;
using SkylineSquabble.App;
using SkylineSquabble.Networking;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 113 (feedback 2026-12-06, item 6): three devices in one online room. "room3-host" opens a room of three
    /// and "room3-join" takes a seat, run twice, each copy signed in with its own "--ugsProfile". All three play the
    /// same monster, so their colours are settled by their order alone. The second to sit down connects to the host
    /// last ("--joinDelay"), and the match still seats the three as the room's cards listed them: the same names in
    /// the same order, in the same colours.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const int RoomOfThree = 3;

        // The monster all three play.
        const int RoomOfThreeCharacter = 0;

        IEnumerator RoomOfThreeScenario(bool hosts)
        {
            string me = Arg("--name") ?? (hosts ? RoomHostName : RoomGuestName);
            Flow.Settings.PlayerName = me;
            Flow.Settings.LookCharacter = RoomOfThreeCharacter;
            if (float.TryParse(Arg("--joinDelay"), NumberStyles.Float, CultureInfo.InvariantCulture, out float delay))
            {
                GameFlow.JoinDelayForTesting = delay;
            }

            // "renameGate" on the host: how long a seat takes no second name. With a long one, the guest that the
            // match moves into another guest's seat is certain to send its name inside that time (2026-12-07: its
            // name was turned away then, and the match showed its monster's name instead).
            if (float.TryParse(Arg("--renameGate"), NumberStyles.Float, CultureInfo.InvariantCulture, out float gate))
            {
                SkylineSquabble.Networking.NetSession.RenameIntervalForTesting = gate;
            }

            yield return WaitSeconds(1.5f);
            yield return OpenRoomList(MenuMode.Versus3);
            if (hosts)
            {
                yield return WaitUntil(() => Flow.RoomsRead || Flow.State != AppState.FindingRooms, 30f, "signed in and the rooms read");
                yield return ClickButton("Btn_Host");
            }
            else
            {
                // A guest takes its seat once the room counts "--after" players, so the two guests come in turn.
                string maker = Arg("--host") ?? RoomHostName;
                string count = (Arg("--after") ?? "1") + "/" + RoomOfThree;
                yield return WaitUntil(() => RoomRowAt(maker, count) >= 0 || Flow.State != AppState.FindingRooms, 120f, "the room listed with " + count);
                yield return WaitSeconds(0.5f);
                int row = RoomRowAt(maker, count);
                Check(row >= 0, "the room is listed with " + count + ": " + Flow.Notice);
                yield return ClickButton("Btn_Room" + Mathf.Max(row, 0));
            }

            yield return WaitUntil(() => (Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == RoomOfThree) || Flow.State == AppState.Menu, 150f, "three in the room");
            yield return WaitSeconds(1f);
            Check(Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == RoomOfThree, "three sit in the room: " + Flow.Notice);
            var names = new string[RoomOfThree];
            var colours = new int[RoomOfThree];
            for (int seat = 0; seat < RoomOfThree; seat++)
            {
                names[seat] = UiText("Lobby_Name" + seat);
                colours[seat] = Ui.LobbySeatColourOf(seat);
            }

            Log("[room3] " + me + "'s room cards: " + SeatsOf(names, colours));
            Check(IsShown("Lobby_Host0"), "the room's maker sits first");
            string order = Arg("--order");
            Check(order == null || string.Join("/", names) == order, "the cards in the order the three came: " + string.Join("/", names));
            Check(colours[0] != colours[1] && colours[1] != colours[2] && colours[0] != colours[2], "three colours for one monster: " + string.Join("/", colours));
            CheckUiFitsScreen("online room of three");
            yield return Screenshot("01-room-" + me);

            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting || Flow.State == AppState.Menu, 150f, "all three ready and the match begun");
            yield return WaitSeconds(1.5f);
            Check(IsFighting && Flow.Session != null && Flow.Session.PlayerCount == RoomOfThree, "the three play: " + Flow.Notice);
            var played = new string[RoomOfThree];
            var worn = new int[RoomOfThree];
            for (int slot = 0; slot < RoomOfThree; slot++)
            {
                played[slot] = Flow.DisplayName(slot);
                worn[slot] = View.ColourOf(slot);
            }

            Log("[room3] " + me + (Flow.Session != null && Flow.Session.IsServer ? " hosts" : " joined") + ", seat " + View.LocalSlot + "; the match's seats: " + SeatsOf(played, worn));
            Check(string.Join("/", played) == string.Join("/", names), "the match seats the three as the room listed them: " + string.Join("/", played));
            for (int slot = 0; slot < RoomOfThree; slot++)
            {
                int seat = System.Array.IndexOf(names, played[slot]);
                Check(seat >= 0 && worn[slot] == colours[seat], played[slot] + " plays in the colour the room showed it in: " + worn[slot] + ", room " + (seat >= 0 ? colours[seat] : -1));
            }
            Check(View.LocalSlot == System.Array.IndexOf(names, me), me + " plays from its room seat: " + View.LocalSlot);
            yield return Screenshot("02-match-" + me + "-seat" + View.LocalSlot);
            yield return WaitSeconds(6f);
        }

        /// <summary>The row of the room opened by <paramref name="name"/> while it counts <paramref name="count"/>, or -1.</summary>
        int RoomRowAt(string name, string count)
        {
            int row = RoomRowOf(name);
            return row >= 0 && UiText("Btn_Room" + row + "/Count") == count ? row : -1;
        }

        static string SeatsOf(string[] names, int[] colours)
        {
            var text = new System.Text.StringBuilder();
            for (int seat = 0; seat < names.Length; seat++)
            {
                text.Append(seat == 0 ? string.Empty : ", ").Append(seat).Append(' ').Append(names[seat]).Append(" colour ").Append(colours[seat]);
            }

            return text.ToString();
        }
    }
}
#endif
