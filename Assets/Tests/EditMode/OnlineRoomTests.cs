using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 090: an online room starts once at least two are in and all are ready, and then the room's owner hosts;
    /// the list shows rooms of the chosen size with a free seat; one device holds one seat; protocol 21.
    /// </summary>
    public sealed class OnlineRoomTests
    {
        const string RelayCode = "6BCD7F";
        const ulong HostKey = 10UL;
        const ulong GuestKey = 20UL;

        const string None = "";

        static MatchPlayer Player(string id, int score, bool ready)
        {
            return new MatchPlayer(id, score, id, 0, ready);
        }

        [Test]
        public void Room_OnePlayerReady_DoesNotStart()
        {
            var players = new List<MatchPlayer> { Player("a", 50, true) };

            Assert.IsFalse(RoomPlan.ReadyToStart(players));
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, RoomPlan.Decide(players, "a", "a", None, out _));
        }

        [Test]
        public void Room_TwoReady_TheRoomsOwnerHosts()
        {
            // Arrange: "b" claims the better machine; "a" opened the room (security review 2026-12-05, finding 2).
            var players = new List<MatchPlayer> { Player("a", 40, true), Player("b", int.MaxValue, true) };

            // Act / Assert
            Assert.IsTrue(RoomPlan.ReadyToStart(players));
            Assert.AreEqual(QuickMatchStep.Host, RoomPlan.Decide(players, "a", "a", None, out _), "the room's owner hosts, whatever the scores say");
            Assert.AreEqual(QuickMatchStep.WaitForHost, RoomPlan.Decide(players, "b", "a", None, out _));
        }

        [Test]
        public void Room_PassedToAnotherPlayer_ThatPlayerHosts()
        {
            // Arrange: whoever opened the room left; the service passed it to "b".
            var players = new List<MatchPlayer> { Player("b", 50, true), Player("c", 50, true) };

            // Act / Assert
            Assert.AreEqual(QuickMatchStep.Host, RoomPlan.Decide(players, "b", "b", None, out _));
            Assert.AreEqual(QuickMatchStep.WaitForHost, RoomPlan.Decide(players, "c", "b", None, out _));
        }

        [Test]
        public void Room_OneNotReady_NobodyStarts()
        {
            var players = new List<MatchPlayer> { Player("a", 50, true), Player("b", 60, false), Player("c", 40, true) };

            Assert.IsFalse(RoomPlan.ReadyToStart(players));
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, RoomPlan.Decide(players, "a", "a", None, out _));
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, RoomPlan.Decide(players, "b", "a", None, out _));
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, RoomPlan.Decide(players, "c", "a", None, out _));
        }

        [Test]
        public void Room_OwnerPublished_TheReadyJoinWithItsCode()
        {
            var players = new List<MatchPlayer> { Player("a", 60, true), Player("b", 50, true) };

            Assert.AreEqual(QuickMatchStep.Join, RoomPlan.Decide(players, "b", "a", RelayCode, out string code));
            Assert.AreEqual(RelayCode, code);
            Assert.AreEqual(QuickMatchStep.WaitForGuests, RoomPlan.Decide(players, "a", "a", RelayCode, out _));
        }

        [Test]
        public void Room_LatecomerNotReady_WaitsWhileTheOthersPlay()
        {
            var players = new List<MatchPlayer> { Player("a", 60, true), Player("b", 50, true), Player("c", 90, false) };

            Assert.AreEqual(QuickMatchStep.WaitForPlayers, RoomPlan.Decide(players, "c", "a", RelayCode, out string code));
            Assert.AreEqual(string.Empty, code, "a player who did not say ready is never sent to the match");
            Assert.AreEqual(QuickMatchStep.Join, RoomPlan.Decide(players, "b", "a", RelayCode, out _), "the ready still join the room's host");
        }

        [Test]
        public void ReadyCount_CountsOnlyTheReady()
        {
            var players = new List<MatchPlayer> { Player("a", 60, true), Player("b", 50, false), Player("c", 40, true) };

            int ready = RoomPlan.ReadyCount(players);

            Assert.AreEqual(2, ready, "a player who took their ready back is not waited for");
            Assert.AreEqual(0, RoomPlan.ReadyCount(null));
        }

        [Test]
        public void Room_PlayerNotInTheList_Waits()
        {
            var players = new List<MatchPlayer> { Player("a", 50, true), Player("b", 50, true) };

            Assert.AreEqual(QuickMatchStep.WaitForPlayers, RoomPlan.Decide(players, "z", "a", None, out _));
            Assert.AreEqual(-1, RoomPlan.IndexOf(players, "z"));
            Assert.AreEqual(1, RoomPlan.IndexOf(players, "b"));
        }

        [Test]
        public void Listed_KeepsTheChosenSizeWithAFreeSeat_InTheServicesOrder()
        {
            var rooms = new List<OnlineRoom>
            {
                new OnlineRoom("r1", "A", 0, 1, 2),
                new OnlineRoom("r2", "B", 0, 2, 2),
                new OnlineRoom("r3", "C", 0, 1, 3),
                new OnlineRoom(string.Empty, "D", 0, 1, 2),
                new OnlineRoom("r5", "E", 1, 1, 2)
            };

            List<OnlineRoom> listed = RoomPlan.Listed(rooms, 2);

            Assert.AreEqual(2, listed.Count, "a full room, a room of another size and one with no id are left out");
            Assert.AreEqual("r1", listed[0].Id);
            Assert.AreEqual("r5", listed[1].Id);
            Assert.AreEqual(1, listed[1].Map, "a room on another map is still listed");
        }

        [Test]
        public void Listed_NoRooms_IsEmpty()
        {
            Assert.AreEqual(0, RoomPlan.Listed(null, 2).Count);
            Assert.AreEqual(0, RoomPlan.Listed(new List<OnlineRoom>(), 4).Count);
        }

        [Test]
        public void Devices_SameKeyTwice_TheSecondIsRefused()
        {
            var devices = new MatchDevices { Host = HostKey };

            Assert.IsTrue(devices.TryAdmit(1UL, GuestKey));
            Assert.IsFalse(devices.TryAdmit(2UL, GuestKey));
            Assert.AreEqual(1, devices.Count);
        }

        [Test]
        public void Devices_TheHostsOwnKey_IsRefused()
        {
            var devices = new MatchDevices { Host = HostKey };

            Assert.IsFalse(devices.TryAdmit(1UL, HostKey));
            Assert.AreEqual(0, devices.Count);
        }

        [Test]
        public void Devices_NoKeySent_IsRefused()
        {
            var devices = new MatchDevices { Host = HostKey };

            Assert.IsFalse(devices.TryAdmit(1UL, 0UL));
        }

        [Test]
        public void Devices_AfterTheirPlayerLeft_MayComeBack()
        {
            var devices = new MatchDevices { Host = HostKey };
            devices.TryAdmit(1UL, GuestKey);

            devices.Release(1UL);

            Assert.IsTrue(devices.TryAdmit(2UL, GuestKey));
        }

        [Test]
        public void Devices_TheSamePlayerAskingAgain_KeepsItsOneSeat()
        {
            var devices = new MatchDevices { Host = HostKey };

            Assert.IsTrue(devices.TryAdmit(1UL, GuestKey));
            Assert.IsTrue(devices.TryAdmit(1UL, GuestKey));
            Assert.AreEqual(1, devices.Count);
        }

        [Test]
        public void Devices_ANewMatch_StartsEmpty()
        {
            var devices = new MatchDevices { Host = HostKey };
            devices.TryAdmit(1UL, GuestKey);

            devices.Clear();

            Assert.AreEqual(0, devices.Count);
            Assert.IsTrue(devices.TryAdmit(2UL, GuestKey));
        }

        [Test]
        public void DeviceKey_SameIdSameKey_AnotherIdAnotherKey()
        {
            Assert.AreEqual(DeviceKey.Of("device-a"), DeviceKey.Of("device-a"));
            Assert.AreNotEqual(DeviceKey.Of("device-a"), DeviceKey.Of("device-b"));
        }

        [Test]
        public void DeviceKey_IsNeverZero()
        {
            Assert.AreNotEqual(0UL, DeviceKey.Of(string.Empty));
            Assert.AreNotEqual(0UL, DeviceKey.Of(null));
            Assert.AreNotEqual(0UL, DeviceKey.ThisDevice);
            Assert.AreEqual(DeviceKey.ThisDevice, DeviceKey.ThisDevice, "this device's key is worked out once");
        }

        [Test]
        public void Payload_CarriesTheMapAndTheDeviceKey()
        {
            const ulong key = 0x0123456789ABCDEFUL;

            byte[] payload = NetProtocol.CreatePayload(NetProtocol.Version, 3, key);

            Assert.IsTrue(NetProtocol.IsCompatible(payload));
            Assert.AreEqual(3, NetProtocol.MapOf(payload));
            Assert.AreEqual(key, NetProtocol.DeviceKeyOf(payload));
        }

        [Test]
        public void Payload_OfAnotherVersionOrMalformed_HasNoDeviceKey()
        {
            Assert.AreEqual(0UL, NetProtocol.DeviceKeyOf(NetProtocol.CreatePayload((ushort)(NetProtocol.Version + 1), 0, GuestKey)));
            Assert.AreEqual(0UL, NetProtocol.DeviceKeyOf(null));
            Assert.AreEqual(0UL, NetProtocol.DeviceKeyOf(new byte[3]));
        }

        [Test]
        public void SameDevice_HasAReasonOfItsOwn()
        {
            Assert.AreNotEqual(NetProtocol.RejectFull, NetProtocol.RejectSameDevice);
            Assert.AreNotEqual(NetProtocol.RejectVersion, NetProtocol.RejectSameDevice);
            Assert.AreNotEqual(NetProtocol.RejectMap, NetProtocol.RejectSameDevice);
        }

        [Test]
        public void ProtocolVersion_IsThirtyTwo()
        {
            // 25: the lobby's owner hosts and writes its code into the lobby's own data (security review 2026-12-05).
            // 26: a flight that runs into a building stops there, and its events say how high (story 101).
            // 27: a state says how long the host has acted on the input it acknowledges (story 105).
            // 28: a request to join carries the player's place in the room (story 113).
            // 29: a client's input says how high its crosshair's point is (story 112).
            // 30: the room's list carries the map load asked for and who has loaded it, a client says when it has,
            //     and a round begins only then (story 118).
            // 31: a state says what the Ferris wheel can still take (story 122).
            // 32: a match's first round holds the map's introduction on its countdown's clock (story 126).
            Assert.AreEqual(32, NetProtocol.Version);
        }
    }
}
