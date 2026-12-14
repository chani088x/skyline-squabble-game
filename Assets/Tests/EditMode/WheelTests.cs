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
    /// Story 078: the Ferris wheel. A monster with a ticket that presses its board key beside the stand rides it
    /// off its stand (story 089; before it, a jump high enough in the finale, story 083, and the jump boost before
    /// that); it rolls fast and always forward, steered left and right like a car (2026-12-01), flattens the buildings it touches and hurts the
    /// monster it hits. It leaves its stand toward the middle of the land and wears out (story 122): the sixth
    /// building or the second monster it hits breaks it, and a blow on its rider wears it instead of knocking the
    /// rider off. Jumping off lets it roll on until it breaks, runs out of time or rolls into the sea; it stands
    /// on its stand again later.
    /// </summary>
    public sealed class WheelTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];
        WheelState Wheel => Sim.Wheel;

        // On the compact arena the wheel stands on the open line y = 0, turned to roll along x.
        static readonly Vector2 Home = new Vector2(-20f, 0f);

        void UseWheel(Vector2 home)
        {
            Config.FerrisWheel = true;
            Config.CompactWheelHome = home;
            Config.CompactWheelAlongX = true;

            // A thin wheel, so that on the open line it touches no building unless a test sends it to one.
            Config.WheelHalfThickness = 1f;
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
            Foe.Position = new Vector2(0f, -24f);
        }

        /// <summary>A spot on the ground beside the stand, in boarding reach.</summary>
        Vector2 BesideTheStand(Vector2 home) => home + new Vector2(0f, Config.WheelStandHalfWidth + Config.MonsterRadius - 0.5f);

        /// <summary>The board key (F) pressed, aiming along +x (story 089).</summary>
        static MonsterInput BoardPress(Vector2 home) => new MonsterInput { Aim = home + (Vector2.right * 10f), Board = true };

        /// <summary>Me with a ticket on the ground beside the wheel, facing along +x; one press of the board key boards.</summary>
        void Board(Vector2 home)
        {
            UseWheel(home);
            Me.Position = BesideTheStand(home);
            Me.Facing = Vector2.right;
            Me.HasWheelTicket = true;
            TickOnce(BoardPress(home));
            Assert.IsTrue(Me.RidingWheel, "on the wheel");
            Sim.ClearEvents();
        }

        static MonsterInput Steer(Vector2 move) => new MonsterInput { Move = move, Aim = Vector2.zero };

        [Test]
        public void Jump_HighBesideTheStandWithoutTheBoardKey_DoesNotRide()
        {
            // Arrange: a ticket in hand, but story 089 boards only on the board key; two jumps no longer do.
            UseWheel(Home);
            Me.Position = BesideTheStand(Home);
            Me.Facing = Vector2.right;
            Me.HasWheelTicket = true;
            var press = new MonsterInput { Jump = true, JumpHeld = true, Aim = Home + (Vector2.right * 10f) };
            var hold = new MonsterInput { JumpHeld = true, Aim = press.Aim };
            float highest = 0f;

            // Act: jump, rise a moment, jump again, and keep holding until down again.
            TickOnce(press);
            for (int i = 0; i < 12; i++)
            {
                TickOnce(hold);
                highest = Mathf.Max(highest, Me.Height);
            }

            TickOnce(press);
            for (int i = 0; i < 60; i++)
            {
                TickOnce(hold);
                highest = Mathf.Max(highest, Me.Height);
            }

            // Assert
            Assert.Greater(highest, 0f, "it jumped");
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelPhase.OnStand, Wheel.Phase);
            Assert.IsTrue(Me.HasWheelTicket, "the ticket is kept");
        }

        [Test]
        public void Board_WithoutATicket_DoesNotRide()
        {
            // Arrange
            UseWheel(Home);
            Me.Position = BesideTheStand(Home);

            // Act
            TickOnce(BoardPress(Home));

            // Assert
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelPhase.OnStand, Wheel.Phase);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.WheelBoarded));
        }

        [Test]
        public void Board_WithATicketOutOfReach_DoesNotRideAndKeepsIt()
        {
            // Arrange: just past the board reach across the stand (story 089).
            UseWheel(Home);
            Me.Position = Home + new Vector2(0f, Config.WheelStandHalfWidth + Config.MonsterRadius + Config.WheelBoardReach + 1f);
            Me.HasWheelTicket = true;

            // Act
            TickOnce(BoardPress(Home));

            // Assert
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelPhase.OnStand, Wheel.Phase);
            Assert.IsTrue(Me.HasWheelTicket, "the ticket is kept");
        }

        [Test]
        public void Board_WithATicketInReach_RidesItOffItsStand()
        {
            // Act
            Board(Home);

            // Assert
            Assert.AreEqual(WheelPhase.Ridden, Wheel.Phase);
            Assert.AreEqual(0, Wheel.Rider);
            Assert.AreEqual(Config.WheelRideHeight, Me.Height, 0.01f);
            Assert.AreEqual(Vector2.right, Wheel.Heading, "it rolls along its own plane, toward the middle of the land");
            Assert.IsFalse(Me.HasWheelTicket, "the ride used the ticket up");
        }

        [Test]
        public void InBoardingReach_BesideTheStand_ReachesAsFarAsItsReachAndTheRadius()
        {
            // Arrange: the wheel's plane along x, so across it is y (story 089).
            Vector2 plane = Vector2.right;
            float across = Config.WheelStandHalfWidth + Config.MonsterRadius + Config.WheelBoardReach;
            float along = Config.WheelRadius;

            // Act / Assert
            Assert.IsTrue(WheelState.InBoardingReach(Home + new Vector2(0f, across - 0.1f), Home, plane, Config), "just inside across");
            Assert.IsTrue(WheelState.InBoardingReach(Home + new Vector2(0f, -(across - 0.1f)), Home, plane, Config), "either side");
            Assert.IsFalse(WheelState.InBoardingReach(Home + new Vector2(0f, across + 0.1f), Home, plane, Config), "just past across");
            Assert.IsTrue(WheelState.InBoardingReach(Home + new Vector2(along - 0.1f, 1f), Home, plane, Config), "just inside along");
            Assert.IsFalse(WheelState.InBoardingReach(Home + new Vector2(along + 0.1f, 1f), Home, plane, Config), "just past along");
        }

        [Test]
        public void Ride_RollsAtTheWheelsSpeed()
        {
            // Arrange
            Board(Home);
            Vector2 start = Wheel.Position;

            // Act
            RunSeconds(0.5f);

            // Assert
            float speed = Config.MoveSpeed * Config.WheelSpeedFactor;
            Assert.AreEqual(speed * 0.5f, (Wheel.Position - start).magnitude, speed * Step * 2f);
            Assert.AreEqual(Wheel.Position, Me.Position, "the rider goes with it");
        }

        [Test]
        public void Ride_HalfASideways_TurnsAtHalfTheRate()
        {
            // Arrange
            Board(Home);

            // Act: half the stick to the left of the wheel for a quarter of a second.
            RunSeconds(0.25f, Steer(new Vector2(0f, 0.5f)));

            // Assert
            float turned = Vector2.Angle(Vector2.right, Wheel.Heading);
            Assert.AreEqual(Config.WheelTurnDegreesPerSecond * 0.5f * 0.25f, turned, Config.WheelTurnDegreesPerSecond * Step * 2f);
        }

        [Test]
        public void Ride_BackwardInput_NeitherTurnsNorSlowsIt()
        {
            // Arrange
            Board(Home);
            Vector2 start = Wheel.Position;

            // Act: the stick held straight back.
            RunSeconds(0.5f, Steer(Vector2.left));

            // Assert: it goes on forward as it was, at its own speed.
            Assert.AreEqual(1f, Wheel.Heading.x, 0.0001f, "not turned");
            float speed = Config.MoveSpeed * Config.WheelSpeedFactor;
            Assert.AreEqual(speed * 0.5f, Wheel.Position.x - start.x, speed * Step * 2f);
        }

        [Test]
        public void Ride_ForwardInput_RollsAsWithout()
        {
            // Arrange
            Board(Home);
            Vector2 start = Wheel.Position;

            // Act
            RunSeconds(0.5f, Steer(Vector2.right));

            // Assert: forward neither turns it nor speeds it up.
            Assert.AreEqual(1f, Wheel.Heading.x, 0.0001f);
            float speed = Config.MoveSpeed * Config.WheelSpeedFactor;
            Assert.AreEqual(speed * 0.5f, Wheel.Position.x - start.x, speed * Step * 2f);
        }

        [Test]
        public void MoveOnWheel_TheStickRight_IsTheWheelsRight()
        {
            // Rolling along +z, the stick's right is +x; rolling along +x, it is -z.
            Assert.AreEqual(Vector2.right, WheelState.MoveOnWheel(Vector2.right, Vector2.up));
            Assert.AreEqual(Vector2.down, WheelState.MoveOnWheel(Vector2.right, Vector2.right));
            Assert.AreEqual(Vector2.right, WheelState.MoveOnWheel(Vector2.up, Vector2.right), "the stick's forward is the wheel's");
        }

        [TestCase(1f, 0f, 1f)]
        [TestCase(-1f, 0f, -1f)]
        [TestCase(0.5f, 0.5f, 0.5f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(0f, -1f, 0f)]
        public void SteerOf_OnlyTheSidewaysPart(float stickX, float stickY, float expected)
        {
            Vector2 heading = new Vector2(0.6f, 0.8f);
            Assert.AreEqual(expected, WheelState.SteerOf(WheelState.MoveOnWheel(new Vector2(stickX, stickY), heading), heading), 0.0001f);
        }

        [Test]
        public void Ride_TheRidersRightKey_KeepsTurningItRight()
        {
            // Arrange: slow, and not worn by the buildings it sweeps as it turns round in its place.
            Board(Home);
            Config.WheelSpeedFactor = 0.1f;
            Config.WheelBuildingWear = 0f;

            // Act: the right key held for a second and a half, read on the wheel's axes as the rider's machine does.
            for (float t = 0f; t < 1.5f - (Step * 0.5f); t += Step)
            {
                TickOnce(Steer(WheelState.MoveOnWheel(Vector2.right, Wheel.Heading)));
            }

            // Assert: round to the right, past where the key first pointed.
            Assert.IsTrue(Me.RidingWheel && Wheel.Phase == WheelPhase.Ridden, "still on it");
            float angle = Mathf.Atan2(Wheel.Heading.y, Wheel.Heading.x) * Mathf.Rad2Deg;
            Assert.AreEqual(-Config.WheelTurnDegreesPerSecond * 1.5f, angle, Config.WheelTurnDegreesPerSecond * Step * 2f);
        }

        [Test]
        public void Ride_SidewaysInput_TurnsItAtItsRate()
        {
            // Arrange
            Board(Home);

            // Act: steer to the side for a quarter of a second.
            RunSeconds(0.25f, Steer(Vector2.up));

            // Assert
            float turned = Vector2.Angle(Vector2.right, Wheel.Heading);
            Assert.AreEqual(Config.WheelTurnDegreesPerSecond * 0.25f, turned, Config.WheelTurnDegreesPerSecond * Step * 2f);
            Assert.Greater(Wheel.Heading.y, 0f, "towards the input");
        }

        [Test]
        public void Roll_OverItsOwnRiderAfterTheJumpOff_LeavesItWhole()
        {
            // Arrange
            Board(Home);
            Config.WheelSpeedFactor = 0.1f;
            float health = Me.Health;

            // Act: off, and down where the wheel is.
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true });
            RunSeconds(2f);

            // Assert
            Assert.AreEqual(health, Me.Health);
            Assert.AreEqual(WheelPhase.Rolling, Wheel.Phase);
        }

        [Test]
        public void Jump_WhileRiding_GetsOffAndTheWheelRollsOn()
        {
            // Arrange
            Board(Home);
            TickOnce();
            Vector2 heading = Wheel.Heading;

            // Act
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true });
            Vector2 at = Wheel.Position;
            RunSeconds(0.2f);

            // Assert
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelPhase.Rolling, Wheel.Phase);
            Assert.AreEqual(-1, Wheel.Rider);
            Assert.Greater(Vector2.Dot(Wheel.Position - at, heading), 0f, "on the way it was going");
            Assert.Less(Me.Height, Config.WheelRideHeight, "the monster drops");
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.WheelLeft && e.Monster == 0) || !Me.RidingWheel);
        }

        [Test]
        public void Roll_AloneForItsSeconds_Breaks()
        {
            // Arrange: slow, so it stays on land.
            Config.WheelSpeedFactor = 0.1f;
            Board(Home);
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true });

            // Act & Assert
            RunSeconds(Config.WheelRollSeconds - 0.2f);
            Assert.AreEqual(WheelPhase.Rolling, Wheel.Phase);
            RunSeconds(0.4f);
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase);
            Assert.AreEqual(WheelState.BrokenByTime, Sim.Events.Single(e => e.Kind == SimEventKind.WheelBroken).Value, "broken by time");
        }

        [Test]
        public void Roll_OffTheLand_FallsIntoTheSea()
        {
            // Arrange
            Board(Home);
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true });

            // Act
            RunSeconds(4f);

            // Assert
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.WheelSunk));
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.WheelBroken));
        }

        [Test]
        public void Gone_AfterItsWait_StandsOnItsStandAgain()
        {
            // Arrange
            Board(Home);
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true });
            RunSeconds(4f);
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase);

            // Act & Assert
            RunSeconds(Config.WheelRespawnSeconds - 2f);
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase, "not before its wait");
            RunSeconds(2f);
            Assert.AreEqual(WheelPhase.OnStand, Wheel.Phase);
            Assert.AreEqual(Home, Wheel.Position);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.WheelRestored));
        }

        [Test]
        public void NewMatch_PutsTheWheelBackAndTheRiderDown()
        {
            // Arrange
            Board(Home);
            Foe.Health = 0f;
            RunSeconds(Step * 2f);

            // Act
            bool began = Sim.BeginMatch();

            // Assert
            Assert.IsTrue(began);
            Assert.AreEqual(WheelPhase.OnStand, Wheel.Phase);
            Assert.IsFalse(Me.RidingWheel);
        }

        [Test]
        public void Snapshot_CarriesTheWheel()
        {
            // Arrange
            Board(Home);
            RunSeconds(0.3f);

            // Act
            Snapshot snapshot = Snapshot.From(Sim, 1, 0, 0);

            // Assert
            Assert.AreEqual(WheelPhase.Ridden, snapshot.Wheel);
            Assert.AreEqual(0, snapshot.WheelRider);
            Assert.AreEqual(Wheel.Position, snapshot.WheelPosition);
            Assert.AreEqual(Wheel.Rolled, snapshot.WheelRolled, 0.001f);
            Assert.AreEqual(Wheel.Heading.x, Mathf.Cos(snapshot.WheelHeading), 0.001f);
        }

        [Test]
        public void Sanitize_AWheelThatCannotBe_IsRefused()
        {
            // Arrange
            UseWheel(Home);
            Snapshot snapshot = Snapshot.From(Sim, 1, 0, 0);
            Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, Sim.Buildings.Length, Config.ArenaHalfSize));

            // Act & Assert
            Snapshot phase = snapshot;
            phase.WheelPhaseCode = (byte)WheelPhase.Gone + 1;
            Assert.IsFalse(NetProtocol.TrySanitize(ref phase, Sim.Buildings.Length, Config.ArenaHalfSize), "a phase that does not exist");
            Snapshot rider = snapshot;
            rider.WheelRider = 5;
            Assert.IsFalse(NetProtocol.TrySanitize(ref rider, Sim.Buildings.Length, Config.ArenaHalfSize), "a rider who is not there");
            Snapshot nowhere = snapshot;
            nowhere.WheelPosition = new Vector2(float.NaN, 0f);
            Assert.IsFalse(NetProtocol.TrySanitize(ref nowhere, Sim.Buildings.Length, Config.ArenaHalfSize), "a place that is no number");
        }

        // ---- Story 122: it leaves its stand toward the middle of the land, and it wears out. ----

        // A stand near the east edge, as Home is near the west one.
        static readonly Vector2 EastHome = new Vector2(20f, 0f);

        // Beside the rider, in a slap's reach.
        const float RiderSlapGap = 3f;

        // Ahead of the wheel, inside its reach.
        const float JustAhead = 5f;

        // Slow enough to stay on land for seconds.
        const float SlowRoll = 0.1f;

        // A little more than a third of the wheel: the third such wear breaks it.
        const float OverAThird = 0.34f;

        /// <summary>Me with a ticket beside the stand, facing and aiming along x the way given; one press of the board key.</summary>
        void BoardFacing(Vector2 home, float way)
        {
            UseWheel(home);
            Me.Position = BesideTheStand(home);
            Me.Facing = Vector2.right * way;
            Me.HasWheelTicket = true;
            TickOnce(new MonsterInput { Aim = Me.Position + (Vector2.right * (way * 10f)), Board = true });
            Assert.IsTrue(Me.RidingWheel, "on the wheel");
        }

        /// <summary>The foe in the air beside the rider slaps it: the blow that reaches a rider in these tests.</summary>
        void SlapTheRider()
        {
            Foe.Position = Me.Position + (Vector2.left * RiderSlapGap);
            Foe.Height = Me.Height;
            Foe.SlapCooldown = 0f;
            Sim.ClearEvents();
            TickOnce(default, new MonsterInput { Slap = true, Aim = Me.Position });
        }

        /// <summary>The foe on the ground just ahead of the wheel, standing still.</summary>
        void PutTheFoeAhead()
        {
            Foe.Position = Wheel.Position + (Wheel.Heading * JustAhead);
            Foe.Knockback = Vector2.zero;
            Foe.Height = 0f;
        }

        [Test]
        public void Board_FacingTheNearEdge_LeavesTowardTheMiddleOfTheLand()
        {
            // Act: the stand near the west edge, the rider facing west, out to sea.
            BoardFacing(Home, -1f);

            // Assert
            Assert.AreEqual(Vector2.right, Wheel.Heading, "east, where there is more land ahead");
        }

        [Test]
        public void Board_AStandNearTheEastEdgeFacingEast_LeavesWest()
        {
            // Act
            BoardFacing(EastHome, 1f);

            // Assert
            Assert.AreEqual(Vector2.left, Wheel.Heading);
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void Board_AStandInTheMiddle_LeavesTheWayTheRiderFaces(float way)
        {
            // Act: as much land either way, so the rider's facing decides as it used to.
            BoardFacing(Vector2.zero, way);

            // Assert
            Assert.AreEqual(Vector2.right * way, Wheel.Heading);
        }

        [Test]
        public void Board_StartsTheRideWithTheWheelWhole()
        {
            // Act
            Board(Home);

            // Assert
            Assert.Greater(Config.WheelDurability, 0f);
            Assert.AreEqual(Config.WheelDurability, Wheel.Durability);
        }

        [Test]
        public void Config_TheSixthBuildingOrTheSecondMonster_WearsTheWheelOut()
        {
            // The counts are the point: the sixth building breaks it as it did before story 122, and the second monster.
            Assert.AreEqual(6, Mathf.CeilToInt(Config.WheelDurability / Config.WheelBuildingWear));
            Assert.AreEqual(2, Mathf.CeilToInt(Config.WheelDurability / Config.WheelMonsterWear));
        }

        [Test]
        public void Roll_IntoBuildings_WearsItByEachAndBreaksWhenWornOut()
        {
            // Arrange: thick enough to reach the buildings either side of the open line (y = +-4.5), each taking
            // a little over a third of it.
            Board(Home);
            Config.WheelBuildingWear = Config.WheelDurability * OverAThird;
            Config.WheelHalfThickness = 2f;

            // Act
            RunSeconds(1.5f);

            // Assert: the third building broke it, and no fourth was flattened.
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase);
            Assert.AreEqual(3, Sim.Events.Count(e => e.Kind == SimEventKind.BuildingBroken));
            Assert.AreEqual(3, Wheel.Broken, "the count is kept");
            Assert.AreEqual(WheelState.BrokenByBuildings, Sim.Events.Single(e => e.Kind == SimEventKind.WheelBroken).Value);
            Assert.IsFalse(Me.RidingWheel, "the rider falls off");
        }

        [Test]
        public void Roll_AloneIntoBuildings_GoesOnWearingOut()
        {
            // Arrange: each building takes half of it; the rider gets off at once.
            Board(Home);
            Config.WheelBuildingWear = Config.WheelDurability * 0.5f;
            Config.WheelHalfThickness = 2f;
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true });

            // Act
            RunSeconds(1.5f);

            // Assert
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase);
            Assert.AreEqual(2, Sim.Events.Count(e => e.Kind == SimEventKind.BuildingBroken));
            Assert.AreEqual(WheelState.BrokenByBuildings, Sim.Events.Single(e => e.Kind == SimEventKind.WheelBroken).Value);
        }

        [Test]
        public void Roll_IntoAMonster_Hurts35WearsItAndRollsOn()
        {
            // Arrange
            Board(new Vector2(-12f, 0f));
            Foe.Position = new Vector2(12f, 0f);
            float before = Foe.Health;

            // Act
            RunSeconds(1f);

            // Assert
            Assert.AreEqual(before - Config.WheelMonsterDamage, Foe.Health, 0.01f);
            Assert.AreEqual(WheelPhase.Ridden, Wheel.Phase, "one monster does not break it");
            Assert.IsTrue(Me.RidingWheel);
            Assert.AreEqual(Config.WheelDurability - Config.WheelMonsterWear, Wheel.Durability, 0.01f);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.WheelBroken));
        }

        [Test]
        public void Roll_IntoTheSameMonster_HitsItAgainOnlyAfterTheRehitSeconds()
        {
            // Arrange: slow, so it stays on land; the foe is kept just ahead of it the whole time.
            Board(Home);
            Config.WheelSpeedFactor = SlowRoll;
            float before = Foe.Health;

            // Act: the first touch, then in its way until just before it can be hit again, then a little longer.
            PutTheFoeAhead();
            TickOnce();
            float afterOne = Foe.Health;
            WheelPhase phaseAfterOne = Wheel.Phase;
            int early = Mathf.FloorToInt(Config.WheelRehitSeconds / Step) - 2;
            for (int i = 0; i < early; i++)
            {
                PutTheFoeAhead();
                TickOnce();
            }

            float inTheWait = Foe.Health;
            for (int i = 0; i < 4; i++)
            {
                PutTheFoeAhead();
                TickOnce();
            }

            // Assert
            Assert.Greater(early, 0, "there is a wait");
            Assert.AreEqual(before - Config.WheelMonsterDamage, afterOne, 0.01f);
            Assert.AreEqual(WheelPhase.Ridden, phaseAfterOne, "it rolls on after the first");
            Assert.AreEqual(afterOne, inTheWait, 0.01f, "not hit again while it waits");
            Assert.AreEqual(before - (2f * Config.WheelMonsterDamage), Foe.Health, 0.01f, "hit again after the wait");
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase, "the second monster it hits wears it out");
            Assert.AreEqual(WheelState.BrokenByAMonster, Sim.Events.Single(e => e.Kind == SimEventKind.WheelBroken).Value);
        }

        [Test]
        public void Hit_OnTheRider_KeepsItOnHurtsItAndWearsTheWheel()
        {
            // Arrange
            Board(Home);
            float health = Me.Health;
            float whole = Wheel.Durability;

            // Act
            SlapTheRider();

            // Assert
            Assert.IsTrue(Me.RidingWheel, "not knocked off");
            Assert.AreEqual(WheelPhase.Ridden, Wheel.Phase);
            Assert.AreEqual(health - Config.SlapDamage, Me.Health, 0.01f, "hurt as ever");
            Assert.AreNotEqual(MonsterAction.Stunned, Me.Action, "not stunned");
            Assert.AreEqual(Vector2.zero, Me.Knockback, "not pushed");
            Assert.Greater(Config.WheelRiderHitWearFactor, 0f);
            Assert.AreEqual(whole - (Config.SlapDamage * Config.WheelRiderHitWearFactor), Wheel.Durability, 0.01f);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.MonsterHit && e.Monster == 0), "the blow is shown");
        }

        [Test]
        public void Hit_OnTheRider_ThatWearsTheWheelOut_BreaksItAndDropsTheRider()
        {
            // Arrange: the wheel can take less than the blow's wear.
            Board(Home);
            Wheel.Durability = Config.SlapDamage * Config.WheelRiderHitWearFactor * 0.5f;

            // Act
            SlapTheRider();

            // Assert
            Assert.AreEqual(WheelPhase.Gone, Wheel.Phase);
            Assert.IsFalse(Me.RidingWheel);
            Assert.AreEqual(WheelState.BrokenByABlow, Sim.Events.Single(e => e.Kind == SimEventKind.WheelBroken).Value);
        }

        [Test]
        public void Hit_OnTheRider_ThatKnocksItOut_TakesItOffTheWheel()
        {
            // Arrange
            Board(Home);
            Me.Health = Config.SlapDamage * 0.5f;

            // Act
            SlapTheRider();

            // Assert
            Assert.AreEqual(0f, Me.Health);
            Assert.IsFalse(Me.RidingWheel, "a monster that is down is not on the wheel");
            Assert.AreEqual(-1, Wheel.Rider);
        }

        [Test]
        public void Snapshot_CarriesWhatTheWheelCanStillTake_AcrossTheWire()
        {
            // Arrange: half worn.
            Board(Home);
            Wheel.Durability = Config.WheelDurability * 0.5f;
            Snapshot sent = Snapshot.From(Sim, 1, 0, 0);

            // Act
            using var writer = new FastBufferWriter(4096, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out Snapshot received);

            // Assert
            Assert.AreEqual(0.5f, received.WheelDurabilityShare, 1f / byte.MaxValue);
            Assert.AreEqual(sent.WheelRolled, received.WheelRolled, 0.0001f, "what was sent before it still arrives");
        }

        [Test]
        public void Snapshot_OfAWheelOnItsStand_SaysItIsWhole()
        {
            // Arrange
            UseWheel(Home);

            // Act
            Snapshot snapshot = Snapshot.From(Sim, 1, 0, 0);

            // Assert
            Assert.AreEqual(1f, snapshot.WheelDurabilityShare, 0.0001f);
        }

        [Test]
        public void Sanitize_AWheelBrokenByABlowOnItsRider_IsKeptAndAnUnknownCauseDropped()
        {
            // Arrange
            UseWheel(Home);
            var byABlow = new SimEvent { Kind = SimEventKind.WheelBroken, Other = -1, Value = WheelState.BrokenByABlow };
            var unknown = new SimEvent { Kind = SimEventKind.WheelBroken, Other = -1, Value = WheelState.BrokenByABlow + 1f };

            // Act / Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref byABlow, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
            Assert.IsFalse(NetProtocol.TrySanitize(ref unknown, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
        }

    }
}
