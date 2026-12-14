using Unity.Collections;
using Unity.Netcode;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// Where a session is: players gathering in the lobby, a game being played, or a game stopped
    /// because a player left (2026-11-28 improvements, phase 4).
    /// </summary>
    public enum SessionStage : byte
    {
        Lobby = 0,
        Match = 1,
        Halted = 2
    }

    /// <summary>One seat of a room: who sits in it, what they are called and wear, and whether they are ready.</summary>
    public struct RosterEntry : INetworkSerializable
    {
        public const byte PresentFlag = 1;
        public const byte ReadyFlag = 2;
        public const byte AiFlag = 4;

        /// <summary>This seat's machine has the map of the round asked for (story 118); the AI's always has.</summary>
        public const byte LoadedFlag = 8;

        /// <summary>The network id of the machine that sits here; the host's own for the host and the AI.</summary>
        public ulong ClientId;
        public FixedString64Bytes Name;
        public int Look;
        public byte Flags;

        /// <summary>Rounds won in the set being played.</summary>
        public byte Wins;

        public bool Present => (Flags & PresentFlag) != 0;
        public bool Ready => (Flags & ReadyFlag) != 0;
        public bool Ai => (Flags & AiFlag) != 0;
        public bool Loaded => (Flags & LoadedFlag) != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Name);
            serializer.SerializeValue(ref Look);
            serializer.SerializeValue(ref Flags);
            serializer.SerializeValue(ref Wins);
        }
    }

    /// <summary>
    /// Everyone in a room, kept by the host and copied to every player as one value. Seats are fields,
    /// not an array, so a copy is a copy. Replication: reliable, sent when it changes (a join, a name,
    /// a look, a ready, a round won; story 118: a round's map asked for, each machine's word that it has it, and
    /// the round begun, so up to six more a round in a room of four), about 320 bytes each time.
    /// </summary>
    public struct Roster : INetworkSerializable
    {
        /// <summary>How many seats the room has: 2 to <see cref="NetProtocol.MaxPlayers"/>.</summary>
        public byte RoomSize;

        /// <summary>The room's rules: see <see cref="ItemRuleFlag"/>.</summary>
        public byte Rules;

        /// <summary>A <see cref="SessionStage"/>.</summary>
        public byte Stage;

        /// <summary>The seat of the player whose leaving stopped the game, while it is stopped.</summary>
        public sbyte Leaver;

        /// <summary>
        /// The number of the map load asked for (story 118): the host gives a new one before every round, and every
        /// machine loads the map again for it. Never 0 once a round has been asked for.
        /// </summary>
        public byte Load;

        /// <summary>1 while the host waits for everyone to load the map of <see cref="Load"/>; 0 once the round has begun.</summary>
        public byte Loading;
        public RosterEntry Seat0;
        public RosterEntry Seat1;
        public RosterEntry Seat2;
        public RosterEntry Seat3;

        /// <summary>Items and special buildings are in play (phase 5).</summary>
        public const byte ItemRuleFlag = 1;

        /// <summary>A random match through Unity Relay (story 088): no one says ready, it begins once the room is full.</summary>
        public const byte QuickMatchFlag = 2;

        public SessionStage SessionStage => (SessionStage)Stage;

        public bool ItemRule => (Rules & ItemRuleFlag) != 0;

        /// <summary>True in a random match (story 088).</summary>
        public bool QuickMatch => (Rules & QuickMatchFlag) != 0;

        public RosterEntry Get(int seat)
        {
            switch (seat)
            {
                case 0: return Seat0;
                case 1: return Seat1;
                case 2: return Seat2;
                default: return Seat3;
            }
        }

        public void Set(int seat, in RosterEntry entry)
        {
            switch (seat)
            {
                case 0: Seat0 = entry; break;
                case 1: Seat1 = entry; break;
                case 2: Seat2 = entry; break;
                default: Seat3 = entry; break;
            }
        }

        /// <summary>How many seats are taken.</summary>
        public int PresentCount
        {
            get
            {
                int count = 0;
                for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
                {
                    count += Get(seat).Present ? 1 : 0;
                }

                return count;
            }
        }

        /// <summary>True when everyone seated is ready; the AI always is.</summary>
        public bool AllReady
        {
            get
            {
                for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
                {
                    RosterEntry entry = Get(seat);
                    if (entry.Present && !entry.Ready && !entry.Ai)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>True while the host waits for the map to be loaded on every machine (story 118).</summary>
        public bool GateOpen => Loading != 0;

        /// <summary>
        /// Host: asks every machine to load the map for a new round. The number changes (never to 0), the AI's seats
        /// have loaded at once and every player's has not.
        /// </summary>
        public void OpenGate()
        {
            Load = Load == byte.MaxValue ? (byte)1 : (byte)(Load + 1);
            Loading = 1;
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = Get(seat);
                entry.Flags = entry.Present && entry.Ai
                    ? (byte)(entry.Flags | RosterEntry.LoadedFlag)
                    : (byte)(entry.Flags & ~RosterEntry.LoadedFlag);
                Set(seat, entry);
            }
        }

        /// <summary>
        /// Host: the machine in <paramref name="seat"/> says it has loaded the map numbered <paramref name="load"/>.
        /// False, and nothing changes, unless that is the load being waited for and a player sits there.
        /// </summary>
        public bool MarkLoaded(int seat, byte load)
        {
            if (!GateOpen || load != Load || seat < 0 || seat >= NetProtocol.MaxPlayers)
            {
                return false;
            }

            RosterEntry entry = Get(seat);
            if (!entry.Present)
            {
                return false;
            }

            entry.Flags |= RosterEntry.LoadedFlag;
            Set(seat, entry);
            return true;
        }

        /// <summary>True when every player seated has loaded the map asked for; an empty seat is not waited for.</summary>
        public bool AllLoaded
        {
            get
            {
                for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
                {
                    RosterEntry entry = Get(seat);
                    if (entry.Present && !entry.Loaded)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>
        /// True when the round may begin: everyone has loaded, or the wait has been as long as
        /// <paramref name="limitSeconds"/> (a machine still loading then joins the round when it is done).
        /// </summary>
        public bool GateMayClose(float waitedSeconds, float limitSeconds)
        {
            return GateOpen && (AllLoaded || waitedSeconds >= limitSeconds);
        }

        /// <summary>Host: the round begins; nobody is waited for any more.</summary>
        public void CloseGate()
        {
            Loading = 0;
        }

        /// <summary>The seat a machine sits in, or -1.</summary>
        public int SeatOf(ulong clientId)
        {
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = Get(seat);
                if (entry.Present && !entry.Ai && entry.ClientId == clientId)
                {
                    return seat;
                }
            }

            return -1;
        }

        /// <summary>The first empty seat within the room's size, or -1 when it is full.</summary>
        public int FreeSeat()
        {
            for (int seat = 0; seat < RoomSize && seat < NetProtocol.MaxPlayers; seat++)
            {
                if (!Get(seat).Present)
                {
                    return seat;
                }
            }

            return -1;
        }

        /// <summary>
        /// Seats the machine <paramref name="clientId"/> in the first empty seat within the room's size and notes its
        /// place in the room there (story 113: <see cref="Order"/> sorts by it when the game begins). The seat, or -1
        /// when the room is full.
        /// </summary>
        public int Seat(ulong clientId, byte place, byte[] places)
        {
            int seat = FreeSeat();
            if (seat < 0)
            {
                return -1;
            }

            Set(seat, new RosterEntry { ClientId = clientId, Flags = RosterEntry.PresentFlag });
            places[seat] = place;
            return seat;
        }

        /// <summary>
        /// Moves everyone seated to the lowest seats, in the order of their places in the room (story 113,
        /// <paramref name="places"/> by seat, the lowest first; equal places keep their seats' order), so a game's
        /// monsters are numbered from 0 with no gaps, as the room listed them. The places move with their players.
        /// </summary>
        public void Order(byte[] places)
        {
            // An insertion sort of at most four, so equal places keep their seats' order.
            var entries = new RosterEntry[NetProtocol.MaxPlayers];
            var sorted = new byte[NetProtocol.MaxPlayers];
            int count = 0;
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = Get(seat);
                if (!entry.Present)
                {
                    continue;
                }

                byte place = places[seat];
                int at = count++;
                while (at > 0 && sorted[at - 1] > place)
                {
                    entries[at] = entries[at - 1];
                    sorted[at] = sorted[at - 1];
                    at--;
                }

                entries[at] = entry;
                sorted[at] = place;
            }

            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                Set(seat, seat < count ? entries[seat] : default);
                places[seat] = seat < count ? sorted[seat] : NetProtocol.NoPlace;
            }
        }

        /// <summary>Rounds each seat has won, for the set rules.</summary>
        public void CopyWins(int[] wins)
        {
            for (int seat = 0; seat < wins.Length && seat < NetProtocol.MaxPlayers; seat++)
            {
                wins[seat] = Get(seat).Wins;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref RoomSize);
            serializer.SerializeValue(ref Rules);
            serializer.SerializeValue(ref Stage);
            serializer.SerializeValue(ref Leaver);
            serializer.SerializeValue(ref Load);
            serializer.SerializeValue(ref Loading);
            Seat0.NetworkSerialize(serializer);
            Seat1.NetworkSerialize(serializer);
            Seat2.NetworkSerialize(serializer);
            Seat3.NetworkSerialize(serializer);
        }
    }
}
