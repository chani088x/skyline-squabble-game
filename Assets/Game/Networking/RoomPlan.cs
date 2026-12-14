using System;
using System.Collections.Generic;

namespace SkylineSquabble.Networking
{
    /// <summary>An online room as the room list shows it (story 090): a lobby someone opened for 2, 3 or 4.</summary>
    public readonly struct OnlineRoom
    {
        public readonly string Id;

        /// <summary>The name of the player who opened it, as they typed it: shown as text, never as markup.</summary>
        public readonly string Name;

        public readonly int Map;
        public readonly int Players;
        public readonly int Size;

        public OnlineRoom(string id, string name, int map, int players, int size)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Map = map;
            Players = players;
            Size = size;
        }
    }

    /// <summary>
    /// The rules of an online room (story 090, the user 2026-12-03: 2·3·4인 대전 → 온라인 방 목록). The player who
    /// opened the room names it and chose its map; the room starts once at least two are in and every one of them
    /// is ready, and then, as in a random match (<see cref="QuickMatchPlan"/>), the lobby's owner hosts: whoever
    /// opened the room, or whom the service passed it to (security review 2026-12-05, finding 2).
    /// Every player reads the same lobby and reaches the same answer on its own.
    /// </summary>
    public static class RoomPlan
    {
        /// <summary>The fewest players a room starts with.</summary>
        public const int MinimumPlayers = 2;

        /// <summary>True once at least <paramref name="minimum"/> are in the room and all of them are ready.</summary>
        public static bool ReadyToStart(IReadOnlyList<MatchPlayer> players, int minimum = MinimumPlayers)
        {
            int count = players?.Count ?? 0;
            return count >= minimum && ReadyCount(players) == count;
        }

        /// <summary>How many in the room say they are ready.</summary>
        public static int ReadyCount(IReadOnlyList<MatchPlayer> players)
        {
            int ready = 0;
            for (int i = 0; players != null && i < players.Count; i++)
            {
                ready += players[i].Ready ? 1 : 0;
            }

            return ready;
        }

        /// <summary>
        /// What the player <paramref name="me"/> in a room does next. A player who is not ready never joins a match:
        /// one who came in after the match began waits, so the match is made of those who said they were ready.
        /// </summary>
        /// <param name="owner">The room's owner, as the service names it.</param>
        /// <param name="hostCode">The owner's code from the lobby's data (<see cref="QuickMatchPlan.HostCode"/>), or empty.</param>
        public static QuickMatchStep Decide(IReadOnlyList<MatchPlayer> players, string me, string owner, string hostCode, out string joinCode, int minimum = MinimumPlayers)
        {
            joinCode = string.Empty;
            int mine = IndexOf(players, me);
            if (mine < 0 || !players[mine].Ready)
            {
                return QuickMatchStep.WaitForPlayers;
            }

            return QuickMatchPlan.Decide(me, owner, hostCode, ReadyToStart(players, minimum), out joinCode);
        }

        /// <summary>Where the player <paramref name="id"/> is in the list, or -1.</summary>
        public static int IndexOf(IReadOnlyList<MatchPlayer> players, string id)
        {
            for (int i = 0; players != null && i < players.Count; i++)
            {
                if (string.Equals(players[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// The room's players in seat order (story 113): the owner first, who hosts and sits in the match's seat 0,
        /// then the others in the order they came. The room's cards and the match's seats both follow it, so each
        /// player keeps one place and one colour from the room into the match.
        /// </summary>
        public static void SeatOrder(IReadOnlyList<MatchPlayer> players, string owner, List<MatchPlayer> into)
        {
            into.Clear();
            int first = IndexOf(players, owner);
            if (first >= 0)
            {
                into.Add(players[first]);
            }

            for (int i = 0; players != null && i < players.Count; i++)
            {
                if (i != first)
                {
                    into.Add(players[i]);
                }
            }
        }

        /// <summary>The place of the player <paramref name="id"/> in <see cref="SeatOrder"/>, from 0, or -1.</summary>
        public static int SeatRankOf(IReadOnlyList<MatchPlayer> players, string owner, string id)
        {
            int mine = IndexOf(players, id);
            int first = IndexOf(players, owner);
            if (mine < 0 || first < 0 || mine == first)
            {
                return mine < 0 ? -1 : first < 0 ? mine : 0;
            }

            return mine < first ? mine + 1 : mine;
        }

        /// <summary>
        /// The rooms a player may pick, in the order shown: the room size the player chose, with a free seat, the oldest
        /// first as the service lists them. Rooms of another size, full ones and ones with no id are left out.
        /// </summary>
        public static List<OnlineRoom> Listed(IReadOnlyList<OnlineRoom> rooms, int size)
        {
            var listed = new List<OnlineRoom>();
            for (int i = 0; rooms != null && i < rooms.Count; i++)
            {
                OnlineRoom room = rooms[i];
                if (room.Id.Length > 0 && room.Size == size && room.Players < room.Size)
                {
                    listed.Add(room);
                }
            }

            return listed;
        }
    }
}
