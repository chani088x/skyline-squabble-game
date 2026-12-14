using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// A joined player's own monster (2026-12-06: stutter and late input on a client). The host's answer is
    /// measured against where the client had foreseen its monster for the same moment, the jump is foreseen by the
    /// rules' own jump, and the moment the other monsters are drawn at never steps.
    /// </summary>
    public sealed class PredictionHistoryTests
    {
        const float WalkSpeed = 14f;
        const double ClientFrame = 1d / 120d;
        const float Tolerance = 0.001f;

        /// <summary>A walk along x at a steady speed, a frame at a time, from time 0.</summary>
        static PredictionHistory Walked(int frames)
        {
            var history = new PredictionHistory();
            for (int frame = 1; frame <= frames; frame++)
            {
                double time = frame * ClientFrame;
                history.Record(time, new Vector2((float)(WalkSpeed * time), 0f), 0f);
            }

            return history;
        }

        [Test]
        public void Reference_IsWhereTheMonsterWasForeseenThatLongAfterTheInput()
        {
            PredictionHistory history = Walked(240);
            const double Sent = 0.5;
            const float Age = 0.0421f;
            history.MarkInput(7, Sent);

            Assert.IsTrue(history.TryReference(7, Age, out Vector2 position, out float height));

            Assert.AreEqual(WalkSpeed * (Sent + Age), position.x, Tolerance);
            Assert.AreEqual(0f, height, Tolerance);
        }

        [Test]
        public void SteadyWalk_HostAnywhereInItsFrame_ShowsNoError()
        {
            PredictionHistory history = Walked(240);
            const double Sent = 0.5;
            history.MarkInput(7, Sent);

            // The host has acted on the input for one of its own frames, or two, or a frame and a send interval:
            // the amount differs with every state. Measured against the same moment, none of it is an error.
            foreach (float age in new[] { 0.004f, 1f / 60f, 1f / 30f, 0.05f, 0.083f })
            {
                var server = new Vector2((float)(WalkSpeed * (Sent + age)), 0f);
                Assert.IsTrue(history.TryReference(7, age, out Vector2 reference, out _));
                Vector2 error = NetProtocol.PredictionError(reference, server, out bool snapped);

                Assert.IsFalse(snapped);
                Assert.Less(error.magnitude, 0.01f, "age " + age);
            }
        }

        [Test]
        public void Shift_MovesEveryRememberedMoment_SoNothingIsCorrectedTwice()
        {
            PredictionHistory history = Walked(120);
            history.MarkInput(3, 0.25);
            Assert.IsTrue(history.TryReference(3, 0.1f, out Vector2 before, out float heightBefore));

            history.Shift(new Vector2(0.4f, -0.2f), 0.5f);
            Assert.IsTrue(history.TryReference(3, 0.1f, out Vector2 after, out float heightAfter));

            Assert.AreEqual(before.x + 0.4f, after.x, Tolerance);
            Assert.AreEqual(before.y - 0.2f, after.y, Tolerance);
            Assert.AreEqual(heightBefore + 0.5f, heightAfter, Tolerance);
        }

        [Test]
        public void Shift_DoesNotMoveWhatIsRecordedAfterIt()
        {
            PredictionHistory history = Walked(120);
            history.Shift(new Vector2(1f, 0f), 0f);
            history.Record(1.5, new Vector2(50f, 0f), 3f);
            history.MarkInput(9, 1.5);

            Assert.IsTrue(history.TryReference(9, 0f, out Vector2 position, out float height));

            Assert.AreEqual(50f, position.x, Tolerance);
            Assert.AreEqual(3f, height, Tolerance);
        }

        [Test]
        public void MomentLaterThanTheNewest_IsTheNewest()
        {
            PredictionHistory history = Walked(120);
            history.MarkInput(4, 0.9);

            Assert.IsTrue(history.TryReference(4, 0.5f, out Vector2 position, out _));

            Assert.AreEqual(WalkSpeed * 1f, position.x, Tolerance);
        }

        [Test]
        public void UnknownInput_OrAMomentNoLongerRemembered_GivesNoReference()
        {
            PredictionHistory history = Walked(PredictionHistory.FrameCapacity + 200);
            history.MarkInput(4, 0.1);

            Assert.IsFalse(history.TryReference(5, 0f, out _, out _), "an input never sent");
            Assert.IsFalse(history.TryReference(4, 0f, out _, out _), "a moment older than the oldest frame kept");
            Assert.IsFalse(new PredictionHistory().TryReference(0, 0f, out _, out _), "nothing recorded");
        }

        [Test]
        public void InputNumbers_WrapAround()
        {
            PredictionHistory history = Walked(240);
            history.MarkInput(ushort.MaxValue, 0.5);
            history.MarkInput(0, 0.6);

            Assert.IsTrue(history.TryReference(ushort.MaxValue, 0f, out Vector2 last, out _));
            Assert.IsTrue(history.TryReference(0, 0f, out Vector2 first, out _));

            Assert.AreEqual(WalkSpeed * 0.5f, last.x, Tolerance);
            Assert.AreEqual(WalkSpeed * 0.6f, first.x, Tolerance);
        }

        [Test]
        public void AnOlderInputInTheSamePlace_IsNotMistakenForTheNewOne()
        {
            PredictionHistory history = Walked(240);
            history.MarkInput(5, 0.5);
            history.MarkInput((ushort)(5 + PredictionHistory.InputCapacity), 0.9);

            Assert.IsFalse(history.TryReference(5, 0f, out _, out _));
        }

        [Test]
        public void Clear_ForgetsFramesInputsAndShifts()
        {
            PredictionHistory history = Walked(60);
            history.MarkInput(2, 0.2);
            history.Shift(Vector2.one, 1f);

            history.Clear();
            history.Record(0.3, Vector2.zero, 0f);

            Assert.AreEqual(1, history.Count);
            Assert.IsFalse(history.TryReference(2, 0f, out _, out _));
        }
    }

    /// <summary>The jump a client foresees is the rules' own (MovementRules), step for step.</summary>
    public sealed class JumpForeseenTests : SimulationTestBase
    {
        [Test]
        public void ForeseenJump_IsTheRulesJump_StepForStep()
        {
            MonsterState monster = Sim.Monsters[0];
            var foreseen = default(MovementRules.JumpState);
            Vector2 aim = monster.Position + monster.Facing;

            // A press, held for a while, let go on the way up (the jump is cut), then a second press in the air.
            for (int step = 0; step < 120; step++)
            {
                bool press = step == 0 || step == 14;
                bool held = step < 6 || (step >= 14 && step < 40);
                var input = new MonsterInput { Jump = press, JumpHeld = held, Aim = aim };
                Sim.Tick(Step, in input, default);

                foreseen.BufferTimer = press ? Config.JumpBufferSeconds : Mathf.Max(0f, foreseen.BufferTimer - Step);
                if (foreseen.BufferTimer > 0f)
                {
                    MovementRules.TryJump(Config, ref foreseen, 1f, out _);
                }

                MovementRules.StepHeight(Config, ref foreseen, held, Step, out _);

                Assert.AreEqual(monster.Height, foreseen.Height, 0.0001f, "step " + step);
                Assert.AreEqual(monster.IsAirborne, foreseen.IsAirborne, "step " + step);
            }

            Assert.IsFalse(monster.IsAirborne, "the jump is over");
        }

        [Test]
        public void TryJump_InTheAirWithNoJumpLeft_ChangesNothing()
        {
            var jump = new MovementRules.JumpState { Height = 3f, VerticalSpeed = -2f, AirJumpsUsed = Config.MaxAirJumps };

            bool jumped = MovementRules.TryJump(Config, ref jump, 1f, out bool fromGround);

            Assert.IsFalse(jumped);
            Assert.IsFalse(fromGround);
            Assert.AreEqual(-2f, jump.VerticalSpeed, 0.0001f);
        }

        [Test]
        public void StepHeight_OnLanding_SaysHowFastItCameDown()
        {
            var jump = new MovementRules.JumpState { Height = 0.05f, VerticalSpeed = -10f, AirJumpsUsed = 1, JumpCut = true };

            bool landed = MovementRules.StepHeight(Config, ref jump, false, Step, out float impactSpeed);

            Assert.IsTrue(landed);
            Assert.AreEqual(10f + (Config.JumpGravity * Step), impactSpeed, 0.0001f);
            Assert.AreEqual(0f, jump.Height);
            Assert.AreEqual(0, jump.AirJumpsUsed);
            Assert.IsFalse(jump.IsAirborne);
        }
    }

    /// <summary>The moment a client draws the other monsters at (SnapshotClock.Advance, 2026-12-06).</summary>
    public sealed class SnapshotClockDrawingTests
    {
        const double SendInterval = 1d / 30d;
        const double Frame = 1d / 120d;

        [Test]
        public void Advance_WhenTheEstimateSteps_NeverStandsStillOrLeaps()
        {
            const double Local = 100d;
            var clock = new SnapshotClock(SendInterval);
            clock.Observe(0d, Local + 0.060);
            double drawn = clock.Advance(Local + 0.060);

            // States arrive unevenly late; now and then a quick one moves the estimate of the clocks at once.
            var lateness = new[] { 0.060, 0.072, 0.065, 0.040, 0.075, 0.061, 0.045, 0.070 };
            int state = 1;
            double now = Local + 0.060;
            for (int frame = 1; frame <= 800; frame++)
            {
                now = Local + 0.060 + (frame * Frame);
                while (Local + (state * SendInterval) + lateness[state % lateness.Length] <= now)
                {
                    clock.Observe(state * SendInterval, Local + (state * SendInterval) + lateness[state % lateness.Length]);
                    state++;
                }

                double next = clock.Advance(now);
                double moved = next - drawn;
                Assert.Greater(moved, (Frame * (1d - SnapshotClock.SlewShare)) - 0.0000001, "frame " + frame);
                Assert.Less(moved, (Frame * (1d + SnapshotClock.SlewShare)) + 0.0000001, "frame " + frame);
                drawn = next;
            }

            Assert.Greater(state, 150, "states kept arriving");
            Assert.AreEqual(clock.RenderTime(now), drawn, 0.02, "and it stays near where it should be");
        }

        [Test]
        public void Advance_FarFromWhereItShouldBe_GoesThereAtOnce()
        {
            var clock = new SnapshotClock(SendInterval);
            clock.Observe(0d, 100d);
            clock.Advance(100d);

            // A much quicker state: the clocks line up a second differently.
            clock.Observe(2d, 100.9);
            double drawn = clock.Advance(100.9 + Frame);

            Assert.AreEqual(clock.RenderTime(100.9 + Frame), drawn, 0.000001);
        }

        [Test]
        public void SlowHost_DelayCoversTheTimeBetweenItsStates()
        {
            // A host drawing 15 frames a second takes a state every frame: twice the send interval apart.
            const double HostFrame = 1d / 15d;
            var clock = new SnapshotClock(SendInterval);
            for (int state = 0; state < 120; state++)
            {
                clock.Observe(state * HostFrame, 100d + (state * HostFrame));
            }

            Assert.AreEqual(HostFrame, clock.Interval, 0.002);
            Assert.GreaterOrEqual(clock.Delay, HostFrame - 0.002);
        }

        [Test]
        public void EvenHost_KeepsTheSendIntervalAndTheLeastDelay()
        {
            var clock = new SnapshotClock(SendInterval);
            for (int state = 0; state < 120; state++)
            {
                clock.Observe(state * SendInterval, 100d + (state * SendInterval));
            }

            Assert.AreEqual(SendInterval, clock.Interval, 0.0001);
            Assert.AreEqual(SnapshotClock.MinimumDelay, clock.Delay, 0.001);
        }

        [Test]
        public void Moment_IsThatLongAfterTheInputBeganToAct_AndUnknownForAnInputNotRemembered()
        {
            // Arrange
            var history = new PredictionHistory();
            const double Sent = 0.5;
            history.MarkInput(7, Sent);

            // Act
            bool known = history.TryMoment(7, 0.04f, out double moment);
            bool other = history.TryMoment(8, 0.04f, out _);

            // Assert: a pull's gauge on the host is measured against the forecast's at this moment (story 117).
            Assert.IsTrue(known);
            Assert.AreEqual(Sent + 0.04f, moment, 0.000001);
            Assert.IsFalse(other);
        }
    }
}
