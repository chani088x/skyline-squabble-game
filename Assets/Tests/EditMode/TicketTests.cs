using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 087: the Ferris wheel ticket. It rises from the ground with the snacks and weapons, one in play at a
    /// time and only while the wheel stands on its stand; walking over it keeps it apart from the hand and the
    /// pouch. Story 089: it is the one way onto the wheel, with the board key (F) pressed beside the stand, and the
    /// ride always uses it up.
    /// </summary>
    public sealed class TicketTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        // On the compact arena the wheel stands on the open line y = 0, turned to roll along x (as in WheelTests).
        static readonly Vector2 Home = new Vector2(-20f, 0f);
        static readonly Vector2 Open = new Vector2(10f, 0f);

        /// <summary>A match with the wheel on its stand, past its countdown.</summary>
        void UseWheel()
        {
            Config.FerrisWheel = true;
            Config.CompactWheelHome = Home;
            Config.CompactWheelAlongX = true;
            Config.WheelHalfThickness = 1f;
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
            Foe.Position = new Vector2(0f, -24f);
        }

        /// <summary>Things rise fast, and almost all of them would be tickets if one may rise.</summary>
        void TicketsMostlyRise()
        {
            Config.GroundItemFirstSeconds = 0.1f;
            Config.GroundItemIntervalSeconds = 0.2f;
            Config.SnackWeights = Config.SnackWeights.Select(_ => 0.001f).ToArray();
            Config.WeaponWeights = Config.WeaponWeights.Select(_ => 0f).ToArray();
            Config.WheelTicketWeight = 1000f;
        }

        int TicketsOnTheGround => Sim.GroundItems.Count(item => GroundItem.IsTicket(item.Kind));

        /// <summary>Me on the ground beside the wheel's stand, in boarding reach, facing along +x.</summary>
        void BesideTheWheel()
        {
            Me.Position = Home + new Vector2(0f, Config.WheelStandHalfWidth + Config.MonsterRadius - 0.5f);
            Me.Facing = Vector2.right;
        }

        /// <summary>The board key (F) pressed, aiming along +x (story 089).</summary>
        static MonsterInput BoardPress => new MonsterInput { Aim = Home + (Vector2.right * 10f), Board = true };

        [Test]
        public void Choose_OnlyTheTicketWeighs_PicksTheTicket()
        {
            // Arrange
            float[] noSnacks = new float[Config.SnackWeights.Length];
            float[] noWeapons = new float[Config.WeaponWeights.Length];

            // Act
            GroundItemKind kind = GroundItem.Choose(noSnacks, noWeapons, 1f, 0.5);

            // Assert
            Assert.AreEqual(GroundItemKind.WheelTicket, kind);
        }

        [Test]
        public void Choose_TheTicketWeighsNothing_NeverPicksIt()
        {
            for (int i = 0; i < 100; i++)
            {
                // Act
                GroundItemKind kind = GroundItem.Choose(Config.SnackWeights, Config.WeaponWeights, 0f, (i + 0.5) / 100.0);

                // Assert
                Assert.AreNotEqual(GroundItemKind.WheelTicket, kind);
            }
        }

        [Test]
        public void Spawn_WheelOnItsStand_RaisesOneTicketAtATime()
        {
            // Arrange: the monsters out of the way, so nothing is picked up.
            TicketsMostlyRise();
            UseWheel();
            Me.Position = new Vector2(24f, 24f);
            Foe.Position = new Vector2(24f, -24f);

            // Act
            RunSeconds(4f);

            // Assert
            Assert.AreEqual(1, TicketsOnTheGround, "one ticket in play");
            Assert.Greater(Sim.GroundItems.Count, 1, "the rest are other things");
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.ItemSpawned && e.Size == (byte)GroundItemKind.WheelTicket));
        }

        [Test]
        public void Spawn_WheelRiddenOffItsStand_RaisesNoTicket()
        {
            // Arrange: Me rides the wheel before anything has risen; a ticket rises only while the wheel is on its stand.
            TicketsMostlyRise();
            UseWheel();
            Foe.Position = new Vector2(24f, -24f);
            Me.HasWheelTicket = true;
            BesideTheWheel();
            TickOnce(BoardPress);
            Assert.IsTrue(Me.RidingWheel, "on the wheel");
            Assert.AreEqual(0, TicketsOnTheGround, "no ticket rose before the ride");
            Sim.ClearEvents();

            // Act
            RunSeconds(1f);

            // Assert
            Assert.AreEqual(WheelPhase.Ridden, Sim.Wheel.Phase);
            Assert.Greater(Sim.Events.Count(e => e.Kind == SimEventKind.ItemSpawned), 0, "other things rose");
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.ItemSpawned && e.Size == (byte)GroundItemKind.WheelTicket));
        }

        [Test]
        public void Spawn_ATicketCarried_RaisesNoOther()
        {
            // Arrange
            TicketsMostlyRise();
            UseWheel();
            Me.Position = new Vector2(24f, 24f);
            Foe.Position = new Vector2(24f, -24f);
            Foe.HasWheelTicket = true;

            // Act
            RunSeconds(3f);

            // Assert
            Assert.Greater(Sim.GroundItems.Count, 0);
            Assert.AreEqual(0, TicketsOnTheGround);
        }

        [Test]
        public void Spawn_NoWheel_RaisesNoTicket()
        {
            // Arrange: the compact arena of the other tests has no wheel.
            TicketsMostlyRise();
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Me.Position = new Vector2(24f, 24f);
            Foe.Position = new Vector2(24f, -24f);

            // Act
            RunSeconds(3f);

            // Assert
            Assert.AreEqual(WheelPhase.Gone, Sim.Wheel.Phase);
            Assert.Greater(Sim.GroundItems.Count, 0);
            Assert.AreEqual(0, TicketsOnTheGround);
        }

        [Test]
        public void Pickup_Ticket_IsKeptApartFromTheHandAndThePouch()
        {
            // Arrange: the pouch already full, so the ticket does not go there.
            UseWheel();
            Me.Position = Open;
            Me.Pouch = (int)GroundItemKind.SnackSmall;
            GroundItem ticket = Sim.SpawnGroundItem(GroundItemKind.WheelTicket, Open);

            // Act
            TickOnce();

            // Assert
            Assert.IsTrue(Me.HasWheelTicket);
            Assert.AreEqual((int)GroundItemKind.SnackSmall, Me.Pouch, "the pouch keeps its snack");
            Assert.IsTrue(Me.HandIsFree, "the hand stays free");
            Assert.AreEqual(0, Sim.GroundItems.Count);
            SimEvent picked = Sim.Events.Single(e => e.Kind == SimEventKind.ItemPicked);
            Assert.AreEqual(0, picked.Monster);
            Assert.AreEqual(ticket.Id, picked.ThrowId);
            Assert.AreEqual((byte)GroundItemKind.WheelTicket, picked.Size);
        }

        [Test]
        public void Pickup_ATicketAlready_LeavesTheSecondOnTheGround()
        {
            // Arrange
            UseWheel();
            Me.Position = Open;
            Me.HasWheelTicket = true;
            Sim.SpawnGroundItem(GroundItemKind.WheelTicket, Open);

            // Act
            TickOnce();

            // Assert
            Assert.AreEqual(1, TicketsOnTheGround);
        }

        [Test]
        public void Board_KeyWithATicketInReach_RidesAndUsesItUp()
        {
            // Arrange
            UseWheel();
            Me.HasWheelTicket = true;
            BesideTheWheel();

            // Act
            TickOnce(BoardPress);

            // Assert
            Assert.IsTrue(Me.RidingWheel, "on the wheel");
            Assert.AreEqual(WheelPhase.Ridden, Sim.Wheel.Phase);
            Assert.IsFalse(Me.HasWheelTicket, "the ride used the ticket up");
            Assert.AreEqual(0, Sim.Events.Single(e => e.Kind == SimEventKind.WheelBoarded).Monster);
        }

        [Test]
        public void Board_KeyWhileTheOtherHoldsTheTicket_DoesNotRide()
        {
            // Arrange: the other monster holds the ticket, not Me.
            UseWheel();
            Foe.HasWheelTicket = true;
            BesideTheWheel();

            // Act
            TickOnce(BoardPress);

            // Assert
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelPhase.OnStand, Sim.Wheel.Phase);
            Assert.IsTrue(Foe.HasWheelTicket, "the other keeps its ticket");
        }

        [Test]
        public void Board_KeyWithATicketOutOfReach_KeepsIt()
        {
            // Arrange: a ticket in hand, but out in the open, far from the stand (story 089).
            UseWheel();
            Me.Position = Open;
            Me.HasWheelTicket = true;

            // Act
            TickOnce(new MonsterInput { Aim = Open + Vector2.right, Board = true });

            // Assert
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelPhase.OnStand, Sim.Wheel.Phase);
            Assert.IsTrue(Me.HasWheelTicket, "the ticket is kept for the wheel");
        }

        [Test]
        public void NewMatch_TakesTheTicketAway()
        {
            // Arrange
            UseWheel();
            Me.HasWheelTicket = true;
            Foe.Health = 0f;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);

            // Act
            Assert.IsTrue(Sim.BeginMatch());

            // Assert
            Assert.IsFalse(Me.HasWheelTicket);
        }

        [Test]
        public void State_CarriesTheTicket_AcrossTheWire()
        {
            // Arrange
            Foe.HasWheelTicket = true;
            Snapshot sent = Snapshot.From(Sim, 1, 0, 0);

            // Act
            using var writer = new FastBufferWriter(4096, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out Snapshot received);

            // Assert
            Assert.IsFalse(received.Monster(0).HasTicket);
            Assert.IsTrue(received.Monster(1).HasTicket);
        }

        [Test]
        public void Sanitize_TicketEvents_AreKept()
        {
            // Arrange
            var spawned = new SimEvent { Kind = SimEventKind.ItemSpawned, Monster = 0, Other = -1, Size = (byte)GroundItemKind.WheelTicket };
            var picked = new SimEvent { Kind = SimEventKind.ItemPicked, Monster = 1, Other = -1, Size = (byte)GroundItemKind.WheelTicket };
            var beyond = new SimEvent { Kind = SimEventKind.ItemPicked, Monster = 1, Other = -1, Size = GroundItem.KindCount };

            // Act / Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref spawned, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
            Assert.IsTrue(NetProtocol.TrySanitize(ref picked, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
            Assert.IsFalse(NetProtocol.TrySanitize(ref beyond, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
        }

        [Test]
        public void Input_BoardKeyPresses_CrossTheWire()
        {
            // Arrange: a client counts its presses of the board key (story 089), so a lost packet cannot lose one.
            var sent = new InputPacket { Sequence = 3, BoardCount = 2, UseItemCount = 1 };

            // Act
            using var writer = new FastBufferWriter(256, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out InputPacket received);

            // Assert
            Assert.AreEqual(sent.BoardCount, received.BoardCount);
            Assert.AreEqual(sent.UseItemCount, received.UseItemCount, "the presses beside it keep their own counts");
            Assert.AreEqual(sent.Sequence, received.Sequence);
        }
    }
}
