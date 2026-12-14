using System;
using System.Collections.Generic;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// One player waiting in a random match's lobby (story 088) or in an online room (story 090), as every player
    /// reads it from the lobby.
    /// </summary>
    public readonly struct MatchPlayer
    {
        public readonly string Id;

        /// <summary>
        /// The machine's hosting score, as its own player wrote it. It no longer chooses the host (security review
        /// 2026-12-05, finding 2): a number a player writes about themselves cannot be trusted with that.
        /// </summary>
        public readonly int Score;

        /// <summary>The name the player typed, as it came from their machine: shown as text, never as markup.</summary>
        public readonly string Name;

        /// <summary>The player's packed look (<see cref="NetProtocol.PackLook"/>), for the room's seat cards.</summary>
        public readonly int Look;

        /// <summary>In an online room: the player has said they are ready to start.</summary>
        public readonly bool Ready;

        public MatchPlayer(string id, int score, string name = null, int look = 0, bool ready = false)
        {
            Id = id ?? string.Empty;
            Score = score;
            Name = name ?? string.Empty;
            Look = look;
            Ready = ready;
        }
    }

    /// <summary>An open lobby of random matches, as a search of the lobbies lists it (story 088).</summary>
    public readonly struct OpenLobby
    {
        public readonly string Id;
        public readonly int Players;
        public readonly DateTime Created;

        public OpenLobby(string id, int players, DateTime created)
        {
            Id = id ?? string.Empty;
            Players = players;
            Created = created;
        }
    }

    /// <summary>What a player in a random match's lobby does next (story 088).</summary>
    public enum QuickMatchStep : byte
    {
        /// <summary>Fewer players than a match needs: wait for more.</summary>
        WaitForPlayers = 0,

        /// <summary>This player owns the lobby and so hosts: open the match and publish its code.</summary>
        Host = 1,

        /// <summary>This player hosts and has published its code: wait for the others to connect.</summary>
        WaitForGuests = 2,

        /// <summary>Another player owns the lobby and has not published its code yet.</summary>
        WaitForHost = 3,

        /// <summary>Another player hosts: connect with its code.</summary>
        Join = 4
    }

    /// <summary>
    /// The rules of a random match (story 088). Every player reads the same lobby and reaches the same answer on its
    /// own: once the lobby is full, the lobby's owner hosts, and the others join with the code the owner wrote into
    /// the lobby's own data.
    ///
    /// The owner hosts since the security review of 2026-12-05 (finding 2, the user: "로비 주인이 방장"). Before, each
    /// player wrote a hosting score and a relay code about themselves and the best score hosted, a published code
    /// first: any player in the lobby could take the match by writing a code, or send everyone to a code that leads
    /// nowhere. Who owns a lobby, and that only its owner writes its data, are the service's own word, which no
    /// player can write over. The owner is whoever opened the lobby, or whom the service passed it to when they left;
    /// the game still shows no room owner (2026-12-02 user: "방장은 없앤다").
    /// </summary>
    public static class QuickMatchPlan
    {
        /// <summary>The characters of a relay's join code, as the relay service gives them (either case).</summary>
        const string CodeCharacters = "6789BCDFGHJKLMNPQRTW";
        const int ShortestCode = 6;
        const int LongestCode = 12;
        const char WrittenBy = '|';

        /// <summary>True for text shaped as the relay service's join codes are: six to twelve of its own characters.</summary>
        public static bool IsRelayCode(string code)
        {
            if (code == null || code.Length < ShortestCode || code.Length > LongestCode)
            {
                return false;
            }

            for (int i = 0; i < code.Length; i++)
            {
                if (CodeCharacters.IndexOf(char.ToUpperInvariant(code[i])) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>What an owner writes into its lobby's data to publish its match: who wrote it, then the code.</summary>
        public static string WriteHostCode(string owner, string code)
        {
            return (owner ?? string.Empty) + WrittenBy + (code ?? string.Empty);
        }

        /// <summary>
        /// The code to reach the owner's match, from what the lobby's data holds: empty unless it was written by the
        /// lobby's owner of now and is shaped as a relay code. A code left by an owner who has gone is nobody's
        /// match, so the lobby's next owner starts its own.
        /// </summary>
        public static string HostCode(string written, string owner)
        {
            if (string.IsNullOrEmpty(written) || string.IsNullOrEmpty(owner))
            {
                return string.Empty;
            }

            int split = written.IndexOf(WrittenBy);
            if (split != owner.Length || string.CompareOrdinal(written, 0, owner, 0, owner.Length) != 0)
            {
                return string.Empty;
            }

            string code = written.Substring(split + 1);
            return IsRelayCode(code) ? code : string.Empty;
        }

        /// <summary>
        /// The lobby a player waiting in the lobby <paramref name="mine"/> (with <paramref name="minePlayers"/> in it)
        /// moves to, or null to stay: the open lobby with the most players, ties to the oldest, then the lower id.
        /// Every waiting player chooses the same way, so lobbies opened at the same moment flow into one; a player
        /// left alone in the oldest lobby still moves to a fuller one. A lobby missing from the list counts as the
        /// newest.
        /// </summary>
        public static string Fuller(IReadOnlyList<OpenLobby> lobbies, string mine, int minePlayers)
        {
            // My own lobby: the count I read myself (the listing may be behind), its age from the listing.
            DateTime created = DateTime.MaxValue;
            for (int i = 0; lobbies != null && i < lobbies.Count; i++)
            {
                if (string.Equals(lobbies[i].Id, mine, StringComparison.Ordinal))
                {
                    created = lobbies[i].Created;
                }
            }

            var best = new OpenLobby(mine, minePlayers, created);
            for (int i = 0; lobbies != null && i < lobbies.Count; i++)
            {
                if (!string.Equals(lobbies[i].Id, mine, StringComparison.Ordinal) && Fuller(lobbies[i], best))
                {
                    best = lobbies[i];
                }
            }

            return string.Equals(best.Id, mine, StringComparison.Ordinal) ? null : best.Id;
        }

        static bool Fuller(in OpenLobby a, in OpenLobby b)
        {
            if (a.Players != b.Players)
            {
                return a.Players > b.Players;
            }

            if (a.Created != b.Created)
            {
                return a.Created < b.Created;
            }

            return string.CompareOrdinal(a.Id, b.Id) < 0;
        }

        /// <summary>
        /// What the player <paramref name="me"/> does next, with <paramref name="needed"/> players to a match.
        /// </summary>
        /// <param name="owner">The lobby's owner, as the service names it.</param>
        /// <param name="hostCode">The owner's code from the lobby's data (<see cref="HostCode"/>), or empty.</param>
        public static QuickMatchStep Decide(IReadOnlyList<MatchPlayer> players, string me, string owner, string hostCode, int needed, out string joinCode)
        {
            return Decide(me, owner, hostCode, (players?.Count ?? 0) >= needed, out joinCode);
        }

        /// <summary>
        /// What the player <paramref name="me"/> does next, once <paramref name="gathered"/> says the lobby has what a
        /// match needs: a random match's four (story 088), or an online room whose players are all ready (story 090).
        /// Nothing a player wrote about themselves is asked: only who owns the lobby and what the owner published.
        /// </summary>
        public static QuickMatchStep Decide(string me, string owner, string hostCode, bool gathered, out string joinCode)
        {
            joinCode = string.Empty;
            bool mine = !string.IsNullOrEmpty(owner) && string.Equals(owner, me, StringComparison.Ordinal);

            // A host keeps its match while it waits; the others join it even if the lobby is not full again yet.
            if (IsRelayCode(hostCode))
            {
                if (mine)
                {
                    return QuickMatchStep.WaitForGuests;
                }

                joinCode = hostCode;
                return QuickMatchStep.Join;
            }

            if (!gathered || string.IsNullOrEmpty(owner))
            {
                return QuickMatchStep.WaitForPlayers;
            }

            return mine ? QuickMatchStep.Host : QuickMatchStep.WaitForHost;
        }
    }
}
