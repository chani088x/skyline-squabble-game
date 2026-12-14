using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    public sealed class NetProtocolTests
    {
        const float ArenaHalfSize = 27f;

        [Test]
        public void Prediction_SmallErrorIsLeftToTheFrames()
        {
            Vector2 error = NetProtocol.PredictionError(new Vector2(5f, 0f), new Vector2(6f, 0f), out bool snapped);
            Assert.IsFalse(snapped);
            Assert.AreEqual(1f, error.x, 0.0001f);
        }

        [Test]
        public void Prediction_LargeErrorIsASnap()
        {
            Vector2 reference = new Vector2(40f, 3f);
            Vector2 server = new Vector2(10f, 3f);
            Vector2 error = NetProtocol.PredictionError(reference, server, out bool snapped);
            Assert.IsTrue(snapped);
            Assert.AreEqual(server, reference + error);
        }

        [Test]
        public void Prediction_ASecondClosesTheSameShareAtAnyFrameRate()
        {
            const float Second = 1f;
            float leftAtThirty = 1f;
            float leftAtTwoForty = 1f;
            for (int frame = 0; frame < 30; frame++)
            {
                leftAtThirty *= 1f - NetProtocol.CorrectionShare(Second / 30f);
            }

            for (int frame = 0; frame < 240; frame++)
            {
                leftAtTwoForty *= 1f - NetProtocol.CorrectionShare(Second / 240f);
            }

            Assert.AreEqual(leftAtThirty, leftAtTwoForty, 0.0001f);
            Assert.Less(leftAtThirty, 0.001f, "a second closes all but a thousandth of an error");
            Assert.AreEqual(0f, NetProtocol.CorrectionShare(0f), 0.0001f);
        }

        [Test]
        public void Payload_MatchingVersionIsAccepted()
        {
            Assert.IsTrue(NetProtocol.IsCompatible(NetProtocol.CreatePayload(NetProtocol.Version)));
        }

        [Test]
        public void Payload_OtherVersionOrMalformedIsRefused()
        {
            Assert.IsFalse(NetProtocol.IsCompatible(NetProtocol.CreatePayload((ushort)(NetProtocol.Version + 1))));
            Assert.IsFalse(NetProtocol.IsCompatible(null));
            Assert.IsFalse(NetProtocol.IsCompatible(new byte[] { 1 }));
            Assert.IsFalse(NetProtocol.IsCompatible(new byte[] { 1, 0, 0, 0 }));
        }

        [Test]
        public void Input_OversizedMoveIsClamped()
        {
            var packet = new InputPacket { Move = new Vector2(50f, 0f), Aim = Vector2.zero };
            Assert.IsTrue(NetProtocol.TrySanitize(ref packet, ArenaHalfSize));
            Assert.AreEqual(1f, packet.Move.magnitude, 0.001f);
        }

        [Test]
        public void Input_FarAimIsClamped()
        {
            var packet = new InputPacket { Move = Vector2.zero, Aim = new Vector2(1e7f, -1e7f) };
            Assert.IsTrue(NetProtocol.TrySanitize(ref packet, ArenaHalfSize));
            Assert.AreEqual(ArenaHalfSize * 2f, packet.Aim.x, 0.001f);
            Assert.AreEqual(-ArenaHalfSize * 2f, packet.Aim.y, 0.001f);
        }

        [Test]
        public void Input_FarAimHeightIsClamped()
        {
            // Arrange: a crosshair's point far up in the sky, and one under the ground.
            var high = new InputPacket { Move = Vector2.zero, Aim = Vector2.zero, AimHeight = 1e7f };
            var low = new InputPacket { Move = Vector2.zero, Aim = Vector2.zero, AimHeight = -50f };

            // Act
            bool highKept = NetProtocol.TrySanitize(ref high, ArenaHalfSize);
            bool lowKept = NetProtocol.TrySanitize(ref low, ArenaHalfSize);

            // Assert
            Assert.IsTrue(highKept && lowKept);
            Assert.AreEqual(ArenaHalfSize * 2f, high.AimHeight, 0.001f);
            Assert.AreEqual(0f, low.AimHeight, 0.001f, "no lower than the ground");
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void Input_NonFiniteAimHeightIsRejected(float height)
        {
            // Arrange
            var packet = new InputPacket { Move = Vector2.zero, Aim = Vector2.zero, AimHeight = height };

            // Act
            bool kept = NetProtocol.TrySanitize(ref packet, ArenaHalfSize);

            // Assert
            Assert.IsFalse(kept);
        }

        [Test]
        public void Input_AimHeight_CrossesTheWire()
        {
            // Arrange
            var sent = new InputPacket { Sequence = 3, Aim = new Vector2(4f, 5f), AimHeight = 9.5f };

            // Act
            using var writer = new FastBufferWriter(256, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out InputPacket received);

            // Assert
            Assert.AreEqual(9.5f, received.AimHeight, 0.0001f);
        }

        [TestCase(float.NaN, 0f)]
        [TestCase(0f, float.NaN)]
        [TestCase(float.PositiveInfinity, 0f)]
        [TestCase(0f, float.NegativeInfinity)]
        public void Input_NonFiniteValuesAreRejected(float x, float y)
        {
            var moving = new InputPacket { Move = new Vector2(x, y), Aim = Vector2.zero };
            Assert.IsFalse(NetProtocol.TrySanitize(ref moving, ArenaHalfSize));

            var aiming = new InputPacket { Move = Vector2.zero, Aim = new Vector2(x, y) };
            Assert.IsFalse(NetProtocol.TrySanitize(ref aiming, ArenaHalfSize));
        }

        [TestCase("  말랑왕  ", "말랑왕")]
        [TestCase("", "")]
        [TestCase("    ", "")]
        [TestCase("a\u0001b\nc", "abc")]
        [TestCase("123456789012345", "123456789012")]
        public void SanitizeName_CleansWhatPlayersSend(string raw, string expected)
        {
            Assert.AreEqual(expected, NetProtocol.SanitizeName(raw));
        }

        [Test]
        public void SanitizeName_NeverSplitsASurrogatePair()
        {
            string raw = new string('a', NetProtocol.MaxNameLength - 1) + "\U0001F600";
            Assert.AreEqual(new string('a', NetProtocol.MaxNameLength - 1), NetProtocol.SanitizeName(raw));
        }

        // ---- names that try to draw over the other player's screen (SEC-004)

        [TestCase("<size=900>X", "size=900X")]
        [TestCase("<color=#0000>", "color=#0000")]
        [TestCase("a<b>c</b>d", "abc/bd")]
        [TestCase("<<>>", "")]
        public void SanitizeName_DropsTheBracketsMarkupIsWrittenWith(string raw, string expected)
        {
            Assert.AreEqual(expected, NetProtocol.SanitizeName(raw));
        }

        [TestCase("ab\u202Ecd", "abcd", TestName = "SanitizeName_DropsARightToLeftOverride")]
        [TestCase("ab\u200Bcd", "abcd", TestName = "SanitizeName_DropsAZeroWidthSpace")]
        [TestCase("ab\u2066cd\u2069", "abcd", TestName = "SanitizeName_DropsDirectionalIsolates")]
        [TestCase("ab\u2028cd", "abcd", TestName = "SanitizeName_DropsALineSeparator")]
        [TestCase("\uFEFFab", "ab", TestName = "SanitizeName_DropsAByteOrderMark")]
        public void SanitizeName_DropsCharactersThatAreNotDrawn(string raw, string expected)
        {
            Assert.AreEqual(expected, NetProtocol.SanitizeName(raw));
        }

        [Test]
        public void SanitizeName_DropsAFormatCharacterOutsideTheBasicPlane()
        {
            // U+E0001 LANGUAGE TAG: a format character written as a surrogate pair.
            Assert.AreEqual("ab", NetProtocol.SanitizeName("a\U000E0001b"));
        }

        [TestCase("뭉치")]
        [TestCase("Player 1")]
        [TestCase("괴수_왕!")]
        [TestCase("a\U0001F600b")]
        public void SanitizeName_LeavesOrdinaryNamesAlone(string name)
        {
            Assert.AreEqual(name, NetProtocol.SanitizeName(name));
        }

        [Test]
        public void SanitizeName_CleanedTwice_IsTheSameAsOnce()
        {
            foreach (string raw in new[] { "<size=900>X", "  ab\u202Ecd  ", "<a> <b>", "뭉치" })
            {
                string once = NetProtocol.SanitizeName(raw);
                Assert.AreEqual(once, NetProtocol.SanitizeName(once), "cleaning " + raw);
            }
        }

        // ---- what a host sends, checked before a client draws from it (SEC-002)

        const int Buildings = 40;
        const int Devices = 0;
        const int Sizes = 3;

        static MonsterSnapshot ValidMonster()
        {
            return new MonsterSnapshot
            {
                Position = new Vector2(3f, -4f),
                Facing = Vector2.up,
                Health = 80f,
                Height = 1.5f,
                Action = (byte)MonsterAction.Free,
                Held = MonsterState.NoBuilding,
                Grabbing = MonsterState.NoBuilding
            };
        }

        static Snapshot ValidSnapshot()
        {
            return new Snapshot
            {
                Sequence = 7,
                Phase = (byte)MatchPhase.Fighting,
                PhaseTimer = 100f,
                Winner = (sbyte)MatchRules.Undecided,
                Count = 2,
                Monster0 = ValidMonster(),
                Monster1 = ValidMonster()
            };
        }

        [Test]
        public void Snapshot_FourMonsters_IsAccepted()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Count = 4;
            snapshot.Monster2 = ValidMonster();
            snapshot.Monster3 = ValidMonster();
            snapshot.Winner = 3;

            Assert.IsTrue(Accepts(snapshot));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(5)]
        [TestCase(255)]
        public void Snapshot_ImpossibleNumberOfMonsters_IsRefused(int count)
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Count = (byte)count;

            Assert.IsFalse(Accepts(snapshot));
        }

        [Test]
        public void Snapshot_WinnerBeyondTheMonstersInTheGame_IsRefused()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Winner = 2;

            Assert.IsFalse(Accepts(snapshot));
        }

        [Test]
        public void Snapshot_ThirdMonsterWithABadBuilding_IsRefused()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Count = 3;
            snapshot.Monster2 = ValidMonster();
            snapshot.Monster2.Held = 30000;

            Assert.IsFalse(Accepts(snapshot));
        }

        static bool Accepts(Snapshot snapshot)
        {
            return NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize);
        }

        static bool Accepts(SimEvent simEvent, int devices = Devices)
        {
            return NetProtocol.TrySanitize(ref simEvent, Buildings, devices, Sizes);
        }

        [Test]
        public void Snapshot_OrdinaryState_IsAcceptedUnchanged()
        {
            // Arrange
            Snapshot snapshot = ValidSnapshot();
            snapshot.Monster0.Held = Buildings - 1;
            snapshot.Monster1.Grabbing = 0;
            snapshot.Winner = (sbyte)MatchRules.Draw;
            Snapshot before = snapshot;

            // Act
            bool accepted = NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize);

            // Assert
            Assert.IsTrue(accepted);
            Assert.AreEqual(before.Monster0.Position, snapshot.Monster0.Position);
            Assert.AreEqual(before.Monster0.Held, snapshot.Monster0.Held);
            Assert.AreEqual(before.Monster1.Grabbing, snapshot.Monster1.Grabbing);
        }

        [TestCase((short)Buildings, TestName = "Snapshot_HeldBuildingOnePastTheLast_IsRefused")]
        [TestCase((short)30000, TestName = "Snapshot_HeldBuildingFarOutOfRange_IsRefused")]
        [TestCase((short)-2, TestName = "Snapshot_HeldBuildingBelowNone_IsRefused")]
        public void Snapshot_HeldBuildingOutOfRange_IsRefused(short held)
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Monster1.Held = held;
            Assert.IsFalse(Accepts(snapshot));
        }

        [Test]
        public void Snapshot_GrabbedBuildingOutOfRange_IsRefused()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Monster0.Grabbing = Buildings;
            Assert.IsFalse(Accepts(snapshot));
        }

        [Test]
        public void Snapshot_PhaseThatDoesNotExist_IsRefused()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Phase = (byte)MatchPhase.Finished + 1;
            Assert.IsFalse(Accepts(snapshot));
        }

        [Test]
        public void Snapshot_ActionThatDoesNotExist_IsRefused()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Monster0.Action = (byte)MonsterAction.Eating + 1;
            Assert.IsFalse(Accepts(snapshot));
        }

        [TestCase((sbyte)2)]
        [TestCase((sbyte)-3)]
        [TestCase((sbyte)100)]
        public void Snapshot_WinnerThatIsNoSlot_IsRefused(sbyte winner)
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Winner = winner;
            Assert.IsFalse(Accepts(snapshot));
        }

        [Test]
        public void Snapshot_NumberThatIsNotANumber_IsRefused()
        {
            Snapshot position = ValidSnapshot();
            position.Monster0.Position = new Vector2(float.NaN, 0f);
            Snapshot health = ValidSnapshot();
            health.Monster1.Health = float.PositiveInfinity;
            Snapshot height = ValidSnapshot();
            height.Monster1.Height = float.NaN;
            Snapshot timer = ValidSnapshot();
            timer.PhaseTimer = float.NegativeInfinity;

            Assert.IsFalse(Accepts(position), "position");
            Assert.IsFalse(Accepts(health), "health");
            Assert.IsFalse(Accepts(height), "height");
            Assert.IsFalse(Accepts(timer), "timer");
        }

        [Test]
        public void Snapshot_PositionFarOutsideTheArena_IsBroughtBack()
        {
            // Arrange
            Snapshot snapshot = ValidSnapshot();
            snapshot.Monster0.Position = new Vector2(1e9f, -1e9f);

            // Act
            bool accepted = NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize);

            // Assert
            Assert.IsTrue(accepted);
            Assert.AreEqual(new Vector2(ArenaHalfSize * 2f, -ArenaHalfSize * 2f), snapshot.Monster0.Position);
        }

        [Test]
        public void Snapshot_GrabProgressOutsideZeroToOne_IsBroughtBack()
        {
            Snapshot snapshot = ValidSnapshot();
            snapshot.Monster0.GrabProgress = 40f;

            Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, Buildings, ArenaHalfSize));
            Assert.AreEqual(1f, snapshot.Monster0.GrabProgress);
        }

        [Test]
        public void Event_ThrowOfABuildingThatDoesNotExist_IsRefused()
        {
            // The case from the audit: a throw of building 30000 broke the client's drawing every frame.
            var thrown = new SimEvent { Kind = SimEventKind.ThrowStarted, Monster = 0, Building = 30000, Size = 1 };
            Assert.IsFalse(Accepts(thrown));
        }

        [TestCase(SimEventKind.GrabStarted)]
        [TestCase(SimEventKind.Grabbed)]
        [TestCase(SimEventKind.ThrowStarted)]
        [TestCase(SimEventKind.ThrowLanded)]
        [TestCase(SimEventKind.BuildingBroken)]
        [TestCase(SimEventKind.BuildingRegrown)]
        public void Event_AboutABuilding_NeedsOneThatExists(SimEventKind kind)
        {
            Assert.IsTrue(Accepts(new SimEvent { Kind = kind, Building = 0 }), "first building");
            Assert.IsTrue(Accepts(new SimEvent { Kind = kind, Building = Buildings - 1 }), "last building");
            Assert.IsFalse(Accepts(new SimEvent { Kind = kind, Building = Buildings }), "one past the last");
            Assert.IsFalse(Accepts(new SimEvent { Kind = kind, Building = MonsterState.NoBuilding }), "no building");
        }

        [Test]
        public void Event_GrabCancelledWithNoBuilding_IsAccepted()
        {
            // The simulation sends this when the building was gone before the pull finished.
            Assert.IsTrue(Accepts(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = 1, Building = MonsterState.NoBuilding }));
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = 1, Building = -2 }));
        }

        [TestCase((sbyte)4)]
        [TestCase((sbyte)-1)]
        [TestCase((sbyte)127)]
        public void Event_MonsterThatIsNoSlot_IsRefused(sbyte monster)
        {
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.MonsterHit, Monster = monster, Other = 0 }));
        }

        [Test]
        public void Event_OtherMonster_MayBeNobodyButNotBeyondAFullRoom()
        {
            Assert.IsTrue(Accepts(new SimEvent { Kind = SimEventKind.HazardHit, Monster = 0, Other = -1 }));
            Assert.IsTrue(Accepts(new SimEvent { Kind = SimEventKind.MonsterHit, Monster = 3, Other = 2 }), "a room of four has slots 0 to 3");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.HazardHit, Monster = 0, Other = 4 }));
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.HazardHit, Monster = 0, Other = -2 }));
        }

        [Test]
        public void Event_KindThatDoesNotExist_IsRefused()
        {
            Assert.IsFalse(Accepts(new SimEvent { Kind = (SimEventKind)((byte)SimEventKind.ItemUsed + 1) }));
            Assert.IsFalse(Accepts(new SimEvent { Kind = (SimEventKind)255 }));
        }

        [Test]
        public void Event_BuildingSizeThatDoesNotExist_IsRefused()
        {
            Assert.IsTrue(Accepts(new SimEvent { Kind = SimEventKind.ThrowLanded, Building = 3, Size = Sizes - 1 }));
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.ThrowLanded, Building = 3, Size = Sizes }));
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.BuildingBroken, Building = 3, Size = 200 }));
        }

        [Test]
        public void Event_AboutADevice_IsRefusedWhereThereAreNoDevices()
        {
            var device = new SimEvent { Kind = SimEventKind.DeviceChanged, Building = 0 };
            var pickup = new SimEvent { Kind = SimEventKind.PickupTaken, Building = 2, Size = (byte)ItemKind.Snack };

            Assert.IsFalse(Accepts(device), "an arena without devices");
            Assert.IsTrue(Accepts(device, 5), "a course with five");
            Assert.IsTrue(Accepts(pickup, 5));
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.PickupTaken, Building = 5, Size = (byte)ItemKind.Snack }, 5), "one past the last device");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.PickupTaken, Building = 2, Size = GameConfig.ItemKindCount }, 5), "an item that does not exist");
        }

        [Test]
        public void Event_NumberThatIsNotANumber_IsRefused()
        {
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.Jumped, A = new Vector2(float.NaN, 0f) }), "A");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.Jumped, B = new Vector2(0f, float.PositiveInfinity) }), "B");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.MonsterHit, Value = float.NaN }), "Value");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.MonsterHit, Value2 = float.NegativeInfinity }), "Value2");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.ThrowStarted, Building = 1, Value3 = float.NaN }), "Value3");
            Assert.IsFalse(Accepts(new SimEvent { Kind = SimEventKind.ThrowStarted, Building = 1, Value4 = float.PositiveInfinity }), "Value4");
        }

        [Test]
        public void EverythingARealMatchSends_IsAccepted()
        {
            // Arrange: a fight on the compact arena in which each monster grabs, drops, throws, slaps,
            // dashes and jumps, so every kind of event a match produces goes through the check.
            var config = ScriptableObject.CreateInstance<GameConfig>();
            config.UseCityLayout = false;
            var sim = new GameSimulation(config, 12345);
            Assert.IsTrue(sim.BeginMatch());
            int buildings = sim.Buildings.Length;
            int sizes = GameConfig.BuildingSizeCount;
            var seen = new HashSet<SimEventKind>();
            int events = 0;
            int snapshots = 0;
            const float step = 0.02f;

            // Act
            for (int tick = 0; tick < 3000 && sim.Phase != MatchPhase.Finished; tick++)
            {
                MonsterState first = sim.Monsters[0];
                MonsterState second = sim.Monsters[1];
                var input0 = new MonsterInput
                {
                    Move = (second.Position - first.Position).normalized,
                    Aim = second.Position,
                    Action = tick % 37 == 0,
                    Dash = tick % 211 == 0,
                    Jump = tick % 173 == 0,
                    CancelGrab = tick % 499 == 0
                };
                BuildingState nearest = sim.Buildings[tick / 200 % buildings];
                var input1 = new MonsterInput
                {
                    Move = (nearest.Position - second.Position).normalized,
                    Aim = tick % 400 < 200 ? nearest.Position : first.Position,
                    Action = tick % 41 == 0,
                    ActionHeld = true,
                    Jump = tick % 157 == 0
                };
                sim.Tick(step, in input0, in input1);
                foreach (SimEvent produced in sim.Events)
                {
                    SimEvent copy = produced;
                    Assert.IsTrue(NetProtocol.TrySanitize(ref copy, buildings, 0, sizes), "refused a real event: " + produced.Kind + " monster " + produced.Monster + " other " + produced.Other + " building " + produced.Building + " size " + produced.Size);
                    seen.Add(produced.Kind);
                    events++;
                }

                sim.ClearEvents();
                Snapshot snapshot = Snapshot.From(sim, (uint)tick, 0, 0);
                Snapshot sent = snapshot;
                Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, buildings, config.ArenaHalfSize), "refused a real snapshot at tick " + tick);
                Assert.AreEqual(sent.Monster0.Position, snapshot.Monster0.Position, "a real position was moved");
                Assert.AreEqual(sent.Monster1.Height, snapshot.Monster1.Height, "a real height was changed");
                snapshots++;
            }

            // Assert
            Object.DestroyImmediate(config);
            Assert.Greater(events, 50, "the fight produced events");
            Assert.Greater(snapshots, 100);
            CollectionAssert.IsSupersetOf(seen, new[] { SimEventKind.PhaseChanged, SimEventKind.GrabStarted, SimEventKind.Grabbed, SimEventKind.ThrowStarted, SimEventKind.ThrowLanded, SimEventKind.Jumped, SimEventKind.Landed }, "kinds seen: " + string.Join(", ", seen));
        }
    }
}
