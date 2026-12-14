using NUnit.Framework;
using SkylineSquabble.Networking;
using Unity.Collections;
using Unity.Netcode;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 118: every round's map is loaded again on every machine, and the host begins the round once all of
    /// them have said so, or once it has waited long enough. What the room's list keeps of that.
    /// </summary>
    public sealed class MapGateTests
    {
        const ulong HostClient = 0UL;
        const ulong GuestClient = 7UL;
        const float Limit = 20f;

        /// <summary>A room of three seats: the host, a guest and the computer's monster.</summary>
        static Roster Room()
        {
            var roster = new Roster { RoomSize = 3, Stage = (byte)SessionStage.Match, Leaver = -1 };
            roster.Set(0, new RosterEntry { ClientId = HostClient, Flags = RosterEntry.PresentFlag | RosterEntry.ReadyFlag });
            roster.Set(1, new RosterEntry { ClientId = GuestClient, Flags = RosterEntry.PresentFlag | RosterEntry.ReadyFlag });
            roster.Set(2, new RosterEntry { ClientId = HostClient, Flags = RosterEntry.PresentFlag | RosterEntry.ReadyFlag | RosterEntry.AiFlag });
            return roster;
        }

        [Test]
        public void OpenGate_AsksForANewLoad_AndOnlyTheAiHasLoaded()
        {
            // Arrange
            Roster roster = Room();
            byte before = roster.Load;

            // Act
            roster.OpenGate();

            // Assert
            Assert.IsTrue(roster.GateOpen);
            Assert.AreNotEqual(before, roster.Load);
            Assert.AreNotEqual(0, roster.Load);
            Assert.IsFalse(roster.Get(0).Loaded);
            Assert.IsFalse(roster.Get(1).Loaded);
            Assert.IsTrue(roster.Get(2).Loaded, "The computer's monster has no machine of its own to wait for");
            Assert.IsFalse(roster.AllLoaded);
        }

        [Test]
        public void OpenGate_AgainForTheNextRound_ForgetsWhoHadLoaded()
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();
            byte first = roster.Load;
            roster.MarkLoaded(0, first);
            roster.MarkLoaded(1, first);
            roster.CloseGate();

            // Act
            roster.OpenGate();

            // Assert
            Assert.AreNotEqual(first, roster.Load);
            Assert.IsFalse(roster.Get(0).Loaded);
            Assert.IsFalse(roster.Get(1).Loaded);
            Assert.IsTrue(roster.Get(2).Loaded);
        }

        [Test]
        public void OpenGate_WhenTheNumberWraps_IsNeverZero()
        {
            // Arrange
            Roster roster = Room();
            roster.Load = byte.MaxValue;

            // Act
            roster.OpenGate();

            // Assert
            Assert.AreEqual(1, roster.Load, "Zero is a room that has not asked for a map yet");
        }

        [Test]
        public void OpenGate_KeepsEverySeatsOtherMarks()
        {
            // Arrange
            Roster roster = Room();
            RosterEntry guest = roster.Get(1);
            guest.Wins = 2;
            roster.Set(1, guest);

            // Act
            roster.OpenGate();

            // Assert
            Assert.IsTrue(roster.Get(1).Present && roster.Get(1).Ready);
            Assert.AreEqual(2, roster.Get(1).Wins);
            Assert.IsTrue(roster.Get(2).Ai);
        }

        [Test]
        public void MarkLoaded_TheLoadAskedFor_IsKept_AndAllHaveLoadedOnceEveryPlayerHas()
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();

            // Act
            bool host = roster.MarkLoaded(0, roster.Load);
            bool afterHost = roster.AllLoaded;
            bool guest = roster.MarkLoaded(1, roster.Load);

            // Assert
            Assert.IsTrue(host);
            Assert.IsFalse(afterHost, "The guest is still loading");
            Assert.IsTrue(guest);
            Assert.IsTrue(roster.AllLoaded);
        }

        [Test]
        public void MarkLoaded_AnEarlierLoad_IsRefused()
        {
            // Arrange: the guest's word about the round before arrives after the next round was asked for.
            Roster roster = Room();
            roster.OpenGate();
            byte earlier = roster.Load;
            roster.CloseGate();
            roster.OpenGate();

            // Act
            bool taken = roster.MarkLoaded(1, earlier);

            // Assert
            Assert.IsFalse(taken);
            Assert.IsFalse(roster.Get(1).Loaded);
        }

        [Test]
        public void MarkLoaded_AfterTheRoundBegan_IsRefused()
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();
            roster.MarkLoaded(0, roster.Load);
            roster.CloseGate();

            // Act
            bool taken = roster.MarkLoaded(1, roster.Load);

            // Assert
            Assert.IsFalse(taken);
            Assert.IsFalse(roster.GateOpen);
        }

        [TestCase(3, TestName = "MarkLoaded_AnEmptySeat_IsRefused")]
        [TestCase(-1, TestName = "MarkLoaded_NoSeat_IsRefused")]
        [TestCase(4, TestName = "MarkLoaded_ASeatPastTheRoom_IsRefused")]
        public void MarkLoaded_WhereNobodySits_IsRefused(int seat)
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();

            // Act
            bool taken = roster.MarkLoaded(seat, roster.Load);

            // Assert
            Assert.IsFalse(taken);
        }

        [Test]
        public void AllLoaded_ASeatLeftEmpty_IsNotWaitedFor()
        {
            // Arrange: the guest has gone while the map loaded.
            Roster roster = Room();
            roster.OpenGate();
            roster.MarkLoaded(0, roster.Load);
            roster.Set(1, default);

            // Act
            bool all = roster.AllLoaded;

            // Assert
            Assert.IsTrue(all);
        }

        [Test]
        public void GateMayClose_WhileAPlayerLoads_OnlyOnceTheWaitIsOver()
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();
            roster.MarkLoaded(0, roster.Load);

            // Act
            bool early = roster.GateMayClose(Limit - 0.1f, Limit);
            bool late = roster.GateMayClose(Limit, Limit);

            // Assert
            Assert.IsFalse(early, "A machine still loading is waited for");
            Assert.IsTrue(late, "... but not longer than the limit: it joins the round when it is done");
        }

        [Test]
        public void GateMayClose_OnceEveryoneHasLoaded_AtOnce()
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();
            roster.MarkLoaded(0, roster.Load);
            roster.MarkLoaded(1, roster.Load);

            // Act
            bool may = roster.GateMayClose(0f, Limit);

            // Assert
            Assert.IsTrue(may);
        }

        [Test]
        public void GateMayClose_WithNoGateOpen_IsFalse()
        {
            // Arrange
            Roster roster = Room();

            // Act
            bool may = roster.GateMayClose(Limit * 2f, Limit);

            // Assert
            Assert.IsFalse(may, "There is no round waiting to begin");
        }

        [Test]
        public void CloseGate_TheRoundHasBegun_AndTheLoadKeepsItsNumber()
        {
            // Arrange
            Roster roster = Room();
            roster.OpenGate();
            byte load = roster.Load;

            // Act
            roster.CloseGate();

            // Assert
            Assert.IsFalse(roster.GateOpen);
            Assert.AreEqual(load, roster.Load, "A machine still loading that map goes on loading it");
        }

        [Test]
        public void Roster_TheLoadAndWhoHasLoaded_CrossTheWire()
        {
            // Arrange
            Roster sent = Room();
            sent.OpenGate();
            sent.MarkLoaded(1, sent.Load);

            // Act
            using var writer = new FastBufferWriter(1024, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out Roster received);

            // Assert
            Assert.AreEqual(sent.Load, received.Load);
            Assert.IsTrue(received.GateOpen);
            Assert.IsFalse(received.Get(0).Loaded);
            Assert.IsTrue(received.Get(1).Loaded);
            Assert.IsTrue(received.Get(2).Loaded);
            Assert.AreEqual((byte)SessionStage.Match, received.Stage);
        }
    }
}
