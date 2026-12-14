using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 073: the city defence's tanks in LAN matches. The host's force writes each tank's pose into
    /// the rules' state; the state carries it to the clients packed small, and they draw it blended like
    /// the monsters. Shots, alerts and flattenings go as events. A shell now hurts 5.
    /// </summary>
    public sealed class TankSyncTests : SimulationTestBase
    {
        const float ArenaHalfSize = 196f;
        const int Buildings = 10;

        static TankState Sample(float x = 12.34f, float yaw = 123.4f)
        {
            return new TankState
            {
                Position = new Vector3(x, 0.56f, -78.9f),
                Yaw = yaw,
                Pitch = -12.5f,
                Roll = 33.3f,
                TurretYaw = -45.6f,
                Alert = (byte)AlertState.Alert
            };
        }

        static Snapshot TwoMonsters()
        {
            return new Snapshot { Count = 2, Phase = (byte)MatchPhase.Fighting, Winner = MatchRules.Undecided };
        }

        [Test]
        public void TankSnapshot_PackedAndUnpacked_KeepsTheTankToTwoCentimetresAndAHundredthOfADegree()
        {
            // Arrange
            TankState state = Sample();

            // Act
            TankState back = TankSnapshot.From(in state).ToState();

            // Assert
            Assert.That(Vector3.Distance(back.Position, state.Position), Is.LessThan(0.02f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(back.Yaw, state.Yaw)), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(back.Pitch, state.Pitch)), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(back.Roll, state.Roll)), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(back.TurretYaw, state.TurretYaw)), Is.LessThan(0.01f));
            Assert.AreEqual(state.Alert, back.Alert);
        }

        [Test]
        public void TankSnapshot_FlungPastTheEdgeOfTheWorld_IsKeptAtTheEdge()
        {
            // Arrange
            TankState far = Sample(5000f);

            // Act
            TankState back = TankSnapshot.From(in far).ToState();

            // Assert
            Assert.That(back.Position.x, Is.EqualTo(TankSnapshot.Reach).Within(0.05f));
        }

        [TestCase(0)]
        [TestCase(6)]
        [TestCase(GameSimulation.MaxTanks)]
        public void Snapshot_WithTanks_ComesThroughTheWireTheSame(int tanks)
        {
            // Arrange
            Snapshot sent = TwoMonsters();
            sent.TankCount = (byte)tanks;
            for (int i = 0; i < tanks; i++)
            {
                TankState state = Sample(i * 10f, i * 40f);
                sent.SetTank(i, TankSnapshot.From(in state));
            }

            // Act
            using var writer = new FastBufferWriter(2048, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            int bytes = writer.Length;
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out Snapshot received);

            // Assert
            Assert.AreEqual(tanks, received.TankCount);
            for (int i = 0; i < tanks; i++)
            {
                Assert.AreEqual(sent.Tank(i), received.Tank(i), "tank " + i);
            }

            Snapshot none = TwoMonsters();
            using var empty = new FastBufferWriter(2048, Allocator.Temp);
            empty.WriteNetworkSerializable(in none);
            Assert.AreEqual(TankSnapshot.Bytes * tanks, bytes - empty.Length, "each tank costs its fifteen bytes and no more");
        }

        [Test]
        public void TankSnapshot_Lerp_BlendsPoseAndTakesTheNewerState()
        {
            // Arrange
            TankState a = Sample(0f, 350f);
            TankState b = Sample(1f, 10f);
            b.Alert = (byte)AlertState.Search;

            // Act
            TankState half = TankSnapshot.Lerp(TankSnapshot.From(in a), TankSnapshot.From(in b), 0.5f).ToState();

            // Assert: the short way round north, and the newer alert state.
            Assert.That(half.Position.x, Is.EqualTo(0.5f).Within(0.02f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(half.Yaw, 0f)), Is.LessThan(0.05f));
            Assert.AreEqual((byte)AlertState.Search, half.Alert);
        }

        [Test]
        public void TankSnapshot_Lerp_FarJump_MovesStraightThere()
        {
            // Arrange: a tank put back on its route after it was flattened.
            TankState flung = Sample(100f);
            TankState back = Sample(10f);

            // Act
            TankState shown = TankSnapshot.Lerp(TankSnapshot.From(in flung), TankSnapshot.From(in back), 0.3f).ToState();

            // Assert
            Assert.That(shown.Position.x, Is.EqualTo(10f).Within(0.02f));
        }

        [Test]
        public void Sanitize_TanksBeyondTheMostAStateCarries_IsRefused()
        {
            // Arrange
            Snapshot snapshot = TwoMonsters();
            snapshot.TankCount = GameSimulation.MaxTanks + 1;

            // Act & Assert
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize));
        }

        [Test]
        public void Sanitize_TankInAStateThatDoesNotExist_IsRefused()
        {
            // Arrange
            Snapshot snapshot = TwoMonsters();
            snapshot.TankCount = 1;
            TankSnapshot tank = TankSnapshot.From(Sample());
            tank.Alert = AlertRules.StateCount;
            snapshot.SetTank(0, tank);

            // Act & Assert
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize));
            tank.Alert = (byte)AlertState.Disabled;
            snapshot.SetTank(0, tank);
            Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize));
        }

        [TestCase(SimEventKind.TankFired)]
        [TestCase(SimEventKind.TankAlert)]
        [TestCase(SimEventKind.TankFlattened)]
        public void Sanitize_TankEvent_NeedsATankThatCanBe(SimEventKind kind)
        {
            // Arrange
            var good = new SimEvent { Kind = kind, Building = GameSimulation.MaxTanks - 1, Other = -1, Value = 1.4f };
            var bad = new SimEvent { Kind = kind, Building = GameSimulation.MaxTanks, Other = -1, Value = 1.4f };

            // Act & Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref good, Buildings, 0, 3));
            Assert.IsFalse(NetProtocol.TrySanitize(ref bad, Buildings, 0, 3));
        }

        [Test]
        public void Sanitize_ShotThatTakesNoTimeOrForever_IsRefused()
        {
            var instant = new SimEvent { Kind = SimEventKind.TankFired, Building = 0, Other = -1, Value = 0f };
            var endless = new SimEvent { Kind = SimEventKind.TankFired, Building = 0, Other = -1, Value = 999f };
            Assert.IsFalse(NetProtocol.TrySanitize(ref instant, Buildings, 0, 3));
            Assert.IsFalse(NetProtocol.TrySanitize(ref endless, Buildings, 0, 3));
        }

        [Test]
        public void Simulation_TanksSet_GoIntoTheStateTheHostSends()
        {
            // Arrange
            TankState state = Sample();

            // Act
            Sim.SetTankCount(3);
            Sim.SetTank(2, in state);
            Snapshot snapshot = Snapshot.From(Sim, 1, 0, 0);

            // Assert
            Assert.AreEqual(3, snapshot.TankCount);
            Assert.That(Vector3.Distance(snapshot.Tank(2).ToState().Position, state.Position), Is.LessThan(0.02f));
        }

        [Test]
        public void Simulation_NewMatch_HasNoTanksUntilTheForceWritesThem()
        {
            // Arrange: a game waiting to begin, as a room is.
            var waiting = new GameSimulation(Config, 7);
            waiting.SetTankCount(6);

            // Act
            bool began = waiting.BeginMatch();

            // Assert
            Assert.IsTrue(began);
            Assert.AreEqual(0, waiting.TankCount);
        }

        [Test]
        public void Simulation_TankFires_RaisesAnEventWithTheShellsWholeFlight()
        {
            // Arrange
            var to = new Vector2(30f, 40f);
            FlightPath path = FlightPath.Open(new Vector2(3f, 4f), to, 2.1f, 0.15f, 6f, 1.4f);

            // Act
            Sim.RaiseTankFired(5, in path);

            // Assert
            SimEvent shot = Sim.Events.Single(e => e.Kind == SimEventKind.TankFired);
            Assert.AreEqual(5, shot.Building);
            Assert.AreEqual(new Vector2(3f, 4f), shot.A);
            Assert.AreEqual(to, shot.B);
            Assert.AreEqual(1.4f, shot.Value);
            Assert.AreEqual(2.1f, shot.Value2);
            Assert.AreEqual(6f, shot.Value3, "its arc (story 101: cut short, it is lower)");
            Assert.AreEqual(0.15f, shot.Value4, "how high it ends");
        }

        [Test]
        public void Simulation_TankAlertedAndFlattened_NameTheMonster()
        {
            // Act
            Sim.RaiseTankAlert(2, 1, new Vector2(5f, 6f));
            Sim.RaiseTankFlattened(3, 0, new Vector2(7f, 8f));
            Sim.RaiseTankFlattened(4, -1, new Vector2(9f, 9f));

            // Assert
            SimEvent alert = Sim.Events.Single(e => e.Kind == SimEventKind.TankAlert);
            Assert.AreEqual(2, alert.Building);
            Assert.AreEqual(1, alert.Monster);
            SimEvent[] flattened = Sim.Events.Where(e => e.Kind == SimEventKind.TankFlattened).ToArray();
            Assert.AreEqual(0, flattened[0].Monster);
            Assert.AreEqual(-1, flattened[1].Other, "flattened by no monster: a building's blast");
            Assert.AreEqual(0, flattened[1].Monster);
        }

        [Test]
        public void ShellDamage_IsThree()
        {
            // 2026-12-01: tank damage nerfed to 3 (was 5 from story 073).
            DefenceConfig config = ScriptableObject.CreateInstance<DefenceConfig>();
            Assert.AreEqual(3f, config.ShellDamage);
            Object.DestroyImmediate(config);
        }
    }
}
