using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 113 (feedback 2026-12-06, item 6): a match's seats follow the room's list, the owner first and then the
    /// others as they came, whatever order their machines connect in, so the colours and the health bars' order are
    /// the room's. When a player leaves and the rest play again, they keep that order.
    /// </summary>
    public sealed class RoomSeatOrderTests
    {
        const ulong HostClient = 0UL;

        static MatchPlayer Player(string id)
        {
            return new MatchPlayer(id, 0, id, 0, true);
        }

        static ulong ClientOf(string id)
        {
            return (ulong)(id[0] - 'a');
        }

        static List<string> Ids(List<MatchPlayer> players)
        {
            var ids = new List<string>();
            foreach (MatchPlayer player in players)
            {
                ids.Add(player.Id);
            }

            return ids;
        }

        /// <summary>A host's room of <paramref name="size"/>: the host in seat 0, at place 0, the others empty.</summary>
        static Roster HostRoom(int size, byte[] places)
        {
            var roster = new Roster { RoomSize = (byte)size };
            roster.Set(0, new RosterEntry { ClientId = HostClient, Flags = RosterEntry.PresentFlag });
            for (int seat = 0; seat < places.Length; seat++)
            {
                places[seat] = seat == 0 ? (byte)0 : NetProtocol.NoPlace;
            }

            return roster;
        }

        /// <summary>The player <paramref name="id"/> connects as its machine would: its place in the payload, read by the host.</summary>
        static void Connect(ref Roster roster, byte[] places, List<MatchPlayer> room, string owner, string id)
        {
            int rank = RoomPlan.SeatRankOf(room, owner, id);
            byte[] payload = NetProtocol.CreatePayload(NetProtocol.Version, 0, 100UL + ClientOf(id), (byte)rank);
            Assert.GreaterOrEqual(roster.Seat(ClientOf(id), NetProtocol.PlaceOf(payload), places), 0, id + " is seated");
        }

        static ulong[] Seated(Roster roster)
        {
            var seated = new ulong[roster.PresentCount];
            for (int seat = 0; seat < seated.Length; seat++)
            {
                Assert.IsTrue(roster.Get(seat).Present, "no gap at seat " + seat);
                seated[seat] = roster.Get(seat).ClientId;
            }

            return seated;
        }

        [Test]
        public void SeatOrder_TheOwnerFirst_ThenTheOthersAsTheyCame()
        {
            // Arrange: "a" opened the room and left; the service passed it to "c", who hosts.
            var players = new List<MatchPlayer> { Player("b"), Player("c"), Player("d") };
            var order = new List<MatchPlayer>();

            // Act
            RoomPlan.SeatOrder(players, "c", order);

            // Assert
            CollectionAssert.AreEqual(new[] { "c", "b", "d" }, Ids(order));
            Assert.AreEqual(0, RoomPlan.SeatRankOf(players, "c", "c"));
            Assert.AreEqual(1, RoomPlan.SeatRankOf(players, "c", "b"));
            Assert.AreEqual(2, RoomPlan.SeatRankOf(players, "c", "d"));
            Assert.AreEqual(-1, RoomPlan.SeatRankOf(players, "c", "x"), "one not in the room has no place");
        }

        [Test]
        public void SeatOrder_TheOwnerOpenedIt_TheRoomsOwnOrder()
        {
            var players = new List<MatchPlayer> { Player("a"), Player("b"), Player("c") };
            var order = new List<MatchPlayer>();

            RoomPlan.SeatOrder(players, "a", order);

            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, Ids(order));
        }

        [Test]
        public void Payload_CarriesThePlace()
        {
            Assert.AreEqual(2, NetProtocol.PlaceOf(NetProtocol.CreatePayload(NetProtocol.Version, 3, 7UL, 2)));
            Assert.AreEqual(NetProtocol.NoPlace, NetProtocol.PlaceOf(NetProtocol.CreatePayload(NetProtocol.Version, 3, 7UL)), "a payload with none has none");
            Assert.AreEqual(NetProtocol.NoPlace, NetProtocol.PlaceOf(NetProtocol.CreatePayload((ushort)(NetProtocol.Version + 1), 3, 7UL, 2)), "another protocol's place is not read");
            Assert.AreEqual(3, NetProtocol.MapOf(NetProtocol.CreatePayload(NetProtocol.Version, 3, 7UL, 2)), "the map is still read");
            Assert.AreEqual(7UL, NetProtocol.DeviceKeyOf(NetProtocol.CreatePayload(NetProtocol.Version, 3, 7UL, 2)), "the device key is still read");
        }

        [Test]
        public void Match_SeatsFollowTheRoom_WhateverOrderTheyConnect()
        {
            // Arrange: a room of four, "a" its owner and host; the others' machines connect d, b, c.
            var room = new List<MatchPlayer> { Player("a"), Player("b"), Player("c"), Player("d") };
            var places = new byte[NetProtocol.MaxPlayers];
            Roster roster = HostRoom(4, places);
            Connect(ref roster, places, room, "a", "d");
            Connect(ref roster, places, room, "a", "b");
            Connect(ref roster, places, room, "a", "c");

            // Act: the game begins.
            roster.Order(places);

            // Assert
            CollectionAssert.AreEqual(new[] { ClientOf("a"), ClientOf("b"), ClientOf("c"), ClientOf("d") }, Seated(roster));
        }

        [Test]
        public void Match_ThreePlayers_TheHostWasPassedTheRoom_SeatsFollowTheRoomsCards()
        {
            // Arrange: the room lists b, c, d; "c" owns it, so its cards read c, b, d. "d" connects first.
            var room = new List<MatchPlayer> { Player("b"), Player("c"), Player("d") };
            var places = new byte[NetProtocol.MaxPlayers];
            Roster roster = HostRoom(3, places);
            roster.Set(0, new RosterEntry { ClientId = ClientOf("c"), Flags = RosterEntry.PresentFlag });
            Connect(ref roster, places, room, "c", "d");
            Connect(ref roster, places, room, "c", "b");

            // Act
            roster.Order(places);

            // Assert
            CollectionAssert.AreEqual(new[] { ClientOf("c"), ClientOf("b"), ClientOf("d") }, Seated(roster));
        }

        [Test]
        public void Match_APlayerLeavesAndTheRestPlayAgain_TheyKeepTheRoomsOrder()
        {
            // Arrange: four seated in the room's order after connecting d, b, c; then "b" leaves mid-game.
            var room = new List<MatchPlayer> { Player("a"), Player("b"), Player("c"), Player("d") };
            var places = new byte[NetProtocol.MaxPlayers];
            Roster roster = HostRoom(4, places);
            Connect(ref roster, places, room, "a", "d");
            Connect(ref roster, places, room, "a", "b");
            Connect(ref roster, places, room, "a", "c");
            roster.Order(places);
            roster.Set(1, default);

            // Act: the rematch begins.
            roster.Order(places);

            // Assert
            CollectionAssert.AreEqual(new[] { ClientOf("a"), ClientOf("c"), ClientOf("d") }, Seated(roster));
        }

        [Test]
        public void Match_AClientAskingForTheHostsPlace_StaysBehindTheHost()
        {
            // Arrange: "b" claims place 0, the host's.
            var places = new byte[NetProtocol.MaxPlayers];
            Roster roster = HostRoom(3, places);
            byte claimed = NetProtocol.PlaceOf(NetProtocol.CreatePayload(NetProtocol.Version, 0, 9UL, 0));
            roster.Seat(ClientOf("b"), claimed, places);

            // Act
            roster.Order(places);

            // Assert
            Assert.AreEqual(1, claimed, "a client's place is 1 or more");
            CollectionAssert.AreEqual(new[] { HostClient, ClientOf("b") }, Seated(roster));
        }

        [Test]
        public void Match_ClientsWithNoPlace_KeepTheOrderTheyCame()
        {
            // Arrange: a match reached by address, not through a room: no places.
            var places = new byte[NetProtocol.MaxPlayers];
            Roster roster = HostRoom(4, places);
            roster.Seat(ClientOf("d"), NetProtocol.NoPlace, places);
            roster.Seat(ClientOf("b"), NetProtocol.NoPlace, places);
            roster.Seat(ClientOf("c"), NetProtocol.NoPlace, places);
            roster.Set(1, default);

            // Act
            roster.Order(places);

            // Assert
            CollectionAssert.AreEqual(new[] { HostClient, ClientOf("b"), ClientOf("c") }, Seated(roster));
        }
    }
}
