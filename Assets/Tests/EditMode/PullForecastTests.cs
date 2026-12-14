using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// A joined player's own pull (story 117): the ring round the crosshair starts on the frame of the press and
    /// fills every frame on this machine's clock; the host's states confirm it, move it or roll it back.
    /// </summary>
    public sealed class PullForecastTests
    {
        const double Frame = 1d / 120d;
        const float FrameSeconds = (float)Frame;
        const float Tolerance = 0.0005f;

        /// <summary>A medium building's pull, and the building pulled.</summary>
        const float PullSeconds = 0.5f;
        const int Building = 7;
        const int OtherBuilding = 11;
        const int Tank = 2;

        /// <summary>The input that carried the press.</summary>
        const ushort Press = 40;

        /// <summary>When the press happened, on the prediction's clock.</summary>
        const double PressedAt = 10d;

        static MonsterSnapshot Free()
        {
            return new MonsterSnapshot
            {
                Action = (byte)MonsterAction.Free,
                Held = MonsterState.NoBuilding,
                Grabbing = MonsterState.NoBuilding,
                HeldTank = MonsterState.NoTank,
                GrabTank = MonsterState.NoTank
            };
        }

        static MonsterSnapshot Pulling(int building, float progress)
        {
            MonsterSnapshot monster = Free();
            monster.Action = (byte)MonsterAction.Grabbing;
            monster.Grabbing = (short)building;
            monster.GrabProgress = progress;
            return monster;
        }

        static MonsterSnapshot Holding(int building)
        {
            MonsterSnapshot monster = Free();
            monster.Held = (short)building;
            return monster;
        }

        /// <summary>A pull begun at <see cref="PressedAt"/> whose press went out as <see cref="Press"/>.</summary>
        static PullForecast Pressed()
        {
            var forecast = new PullForecast();
            forecast.Begin(PressedAt, Building, MonsterState.NoTank, PullSeconds);
            forecast.MarkSent(Press);
            return forecast;
        }

        /// <summary>Holds the key for a number of frames; returns the clock after them.</summary>
        static double Hold(PullForecast forecast, double from, int frames)
        {
            double now = from;
            for (int i = 0; i < frames; i++)
            {
                now += Frame;
                forecast.Advance(now, FrameSeconds, true, false);
            }

            return now;
        }

        [Test]
        public void Press_GaugeStartsEmptyOnThatFrame()
        {
            PullForecast forecast = Pressed();

            Assert.AreEqual(PullStage.Pulling, forecast.Stage);
            Assert.AreEqual(Building, forecast.Building);
            Assert.AreEqual(0f, forecast.Progress(PressedAt), Tolerance);
        }

        [Test]
        public void Held_GaugeFillsTheSameAmountEveryFrame()
        {
            PullForecast forecast = Pressed();
            float step = FrameSeconds / PullSeconds;
            double now = PressedAt;
            float before = forecast.Progress(now);

            for (int frame = 0; frame < 40; frame++)
            {
                now += Frame;
                forecast.Advance(now, FrameSeconds, true, false);
                float after = forecast.Progress(now);
                Assert.AreEqual(step, after - before, Tolerance, "frame " + frame);
                before = after;
            }
        }

        [Test]
        public void HeldToTheEnd_GaugeIsFullAfterThePullSeconds()
        {
            PullForecast forecast = Pressed();

            double now = Hold(forecast, PressedAt, 60);

            Assert.AreEqual(1f, forecast.Progress(now), Tolerance);
            Assert.AreEqual(PullStage.Pulling, forecast.Stage, "full, it waits for the host to hand the building over");
        }

        [Test]
        public void HostSawThePressAndShowsNoPull_RolledBack()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 12);
            MonsterSnapshot host = Free();

            PullChange change = forecast.Reconcile(in host, 0f, Press, true, PressedAt + 0.02, now);

            Assert.AreEqual(PullChange.RolledBack, change);
            Assert.AreEqual(PullStage.None, forecast.Stage);
            Assert.AreEqual(0f, forecast.Progress(now), Tolerance);
            Assert.AreEqual(1, forecast.RollBacks);

            MonsterSnapshot drawn = host;
            forecast.Apply(ref drawn, now);
            Assert.AreEqual((byte)MonsterAction.Free, drawn.Action, "the monster is drawn as the host has it");
            Assert.AreEqual(MonsterState.NoBuilding, drawn.Grabbing);
        }

        [Test]
        public void HostHasNotHeardOfThePress_NothingIsRolledBack()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 6);
            MonsterSnapshot host = Free();

            PullChange change = forecast.Reconcile(in host, 0f, (ushort)(Press - 1), true, PressedAt - 0.01, now);

            Assert.AreEqual(PullChange.None, change);
            Assert.AreEqual(PullStage.Pulling, forecast.Stage);
            Assert.IsFalse(forecast.Confirmed);
        }

        [Test]
        public void HostHasTheMonsterStunnedBeforeThePress_RolledBackAtOnce()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 3);
            MonsterSnapshot host = Free();
            host.Action = (byte)MonsterAction.Stunned;

            PullChange change = forecast.Reconcile(in host, 0f, (ushort)(Press - 1), true, PressedAt - 0.01, now);

            Assert.AreEqual(PullChange.RolledBack, change);
            Assert.AreEqual(PullStage.None, forecast.Stage);
        }

        [Test]
        public void HostShowsTheSamePullForTheSameMoment_GaugeDoesNotMove()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 24);
            float before = forecast.Progress(now);

            // The state stands for a moment 0.1 s after the press: the host's gauge is where the forecast's was then.
            MonsterSnapshot host = Pulling(Building, 0.1f / PullSeconds);
            PullChange change = forecast.Reconcile(in host, PullSeconds, Press, true, PressedAt + 0.1, now);

            Assert.AreEqual(PullChange.None, change);
            Assert.IsTrue(forecast.Confirmed);
            Assert.AreEqual(before, forecast.Progress(now), Tolerance);
            now += Frame;
            forecast.Advance(now, FrameSeconds, true, false);
            Assert.AreEqual(before + (FrameSeconds / PullSeconds), forecast.Progress(now), Tolerance);
        }

        [Test]
        public void HostAFrameOrTwoOff_IsNotChased()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 24);
            float step = FrameSeconds / PullSeconds;

            // 30 ms behind the forecast: a host frame and an input that came a little late.
            MonsterSnapshot host = Pulling(Building, (0.1f - 0.03f) / PullSeconds);
            forecast.Reconcile(in host, PullSeconds, Press, true, PressedAt + 0.1, now);

            float before = forecast.Progress(now);
            for (int frame = 0; frame < 10; frame++)
            {
                now += Frame;
                forecast.Advance(now, FrameSeconds, true, false);
                float after = forecast.Progress(now);
                Assert.AreEqual(step, after - before, Tolerance, "frame " + frame);
                before = after;
            }
        }

        [Test]
        public void HostWellBehind_GaugeSlowsToItButNeverStopsOrGoesBack()
        {
            var forecast = new PullForecast();
            const float LongPull = 2.5f;
            forecast.Begin(PressedAt, Building, MonsterState.NoTank, LongPull);
            forecast.MarkSent(Press);
            double now = Hold(forecast, PressedAt, 36);
            float step = FrameSeconds / LongPull;

            // The host started 0.12 s after the forecast did (the press's own packet was lost).
            const float Behind = 0.12f;
            MonsterSnapshot host = Pulling(Building, (0.2f - Behind) / LongPull);
            forecast.Reconcile(in host, LongPull, Press, true, PressedAt + 0.2, now);

            float before = forecast.Progress(now);
            float slowest = float.MaxValue;
            for (int frame = 0; frame < 120; frame++)
            {
                now += Frame;
                forecast.Advance(now, FrameSeconds, true, false);
                float after = forecast.Progress(now);
                slowest = System.Math.Min(slowest, after - before);
                Assert.Greater(after - before, step * (PullForecast.SlowestShare - 0.01f), "frame " + frame);
                Assert.LessOrEqual(after - before, step + Tolerance, "frame " + frame);
                before = after;
            }

            Assert.Less(slowest, step * 0.9f, "it did slow down");

            // A second on, it is where the host's gauge will be at that moment.
            float hostThen = (float)(now - PressedAt - Behind) / LongPull;
            Assert.AreEqual(hostThen, forecast.Progress(now), 0.005f);
        }

        [Test]
        public void HostWellAhead_GaugeCatchesUpWithoutAJump()
        {
            var forecast = new PullForecast();
            const float LongPull = 2.5f;
            forecast.Begin(PressedAt, Building, MonsterState.NoTank, LongPull);
            forecast.MarkSent(Press);
            double now = Hold(forecast, PressedAt, 36);
            float step = FrameSeconds / LongPull;

            const float Ahead = 0.1f;
            MonsterSnapshot host = Pulling(Building, (0.2f + Ahead) / LongPull);
            forecast.Reconcile(in host, LongPull, Press, true, PressedAt + 0.2, now);

            float before = forecast.Progress(now);
            for (int frame = 0; frame < 120; frame++)
            {
                now += Frame;
                forecast.Advance(now, FrameSeconds, true, false);
                float after = forecast.Progress(now);
                Assert.GreaterOrEqual(after - before, step - Tolerance, "frame " + frame);
                Assert.LessOrEqual(after - before, (step * PullForecast.FastestShare) + Tolerance, "frame " + frame);
                before = after;
            }

            Assert.AreEqual((float)(now - PressedAt + Ahead) / LongPull, forecast.Progress(now), 0.005f);
        }

        [Test]
        public void HostFarOff_GaugeIsPutWhereTheHostHasIt()
        {
            var forecast = new PullForecast();
            const float LongPull = 2.5f;
            forecast.Begin(PressedAt, Building, MonsterState.NoTank, LongPull);
            forecast.MarkSent(Press);
            double now = Hold(forecast, PressedAt, 108);

            // The host is 0.6 s ahead: more than can be smoothed.
            MonsterSnapshot host = Pulling(Building, (0.8f + 0.6f) / LongPull);
            forecast.Reconcile(in host, LongPull, Press, true, PressedAt + 0.8, now);

            Assert.AreEqual((float)(now - PressedAt + 0.6) / LongPull, forecast.Progress(now), Tolerance);
        }

        [Test]
        public void HostTookAnotherBuilding_ThatOneComesUp()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 12);
            const float OtherSeconds = 0.9f;

            MonsterSnapshot host = Pulling(OtherBuilding, 0.05f / OtherSeconds);
            PullChange change = forecast.Reconcile(in host, OtherSeconds, Press, true, PressedAt + 0.05, now);

            Assert.AreEqual(PullChange.None, change);
            Assert.AreEqual(PullStage.Pulling, forecast.Stage);
            Assert.AreEqual(OtherBuilding, forecast.Building);
            Assert.AreEqual(OtherSeconds, forecast.Duration, Tolerance);
            Assert.AreEqual((float)(now - PressedAt) / OtherSeconds, forecast.Progress(now), Tolerance);
        }

        [Test]
        public void HostHasTheBuildingInHand_ForecastEnds()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 70);
            MonsterSnapshot host = Holding(Building);

            PullChange change = forecast.Reconcile(in host, 0f, Press, true, PressedAt + 0.52, now);

            Assert.AreEqual(PullChange.HandedOver, change);
            Assert.AreEqual(PullStage.None, forecast.Stage);
            Assert.AreEqual(0, forecast.RollBacks);
        }

        [Test]
        public void TankPulled_InHandOnTheHost_ForecastEnds()
        {
            var forecast = new PullForecast();
            forecast.Begin(PressedAt, MonsterState.NoBuilding, Tank, 0.4f);
            forecast.MarkSent(Press);
            double now = Hold(forecast, PressedAt, 60);
            MonsterSnapshot host = Free();
            host.HeldTank = Tank;

            Assert.AreEqual(PullChange.HandedOver, forecast.Reconcile(in host, 0f, Press, true, PressedAt + 0.42, now));
        }

        [Test]
        public void KeyLetGoBeforeFull_PullEndsHereAtOnce_AndTheHostsOldPullIsNotShown()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 20);

            now += Frame;
            PullChange change = forecast.Advance(now, FrameSeconds, false, false);

            Assert.AreEqual(PullChange.LetGo, change);
            Assert.AreEqual(PullStage.LetGo, forecast.Stage);
            Assert.AreEqual(0f, forecast.Progress(now), Tolerance);
            Assert.IsTrue(forecast.WantsSequence, "the next input sent carries the key up");

            const ushort Release = Press + 3;
            forecast.MarkSent(Release);

            // A state from before the host heard: it still shows the pull. It is not drawn.
            MonsterSnapshot host = Pulling(Building, 0.3f);
            Assert.AreEqual(PullChange.None, forecast.Reconcile(in host, PullSeconds, (ushort)(Release - 1), true, now - 0.08, now));
            Assert.AreEqual(PullStage.LetGo, forecast.Stage);
            Assert.AreEqual((byte)MonsterAction.Free, forecast.ActionOf(in host));
            MonsterSnapshot drawn = host;
            forecast.Apply(ref drawn, now);
            Assert.AreEqual((byte)MonsterAction.Free, drawn.Action);
            Assert.AreEqual(MonsterState.NoBuilding, drawn.Grabbing);
            Assert.AreEqual(0f, drawn.GrabProgress, Tolerance);

            // The host has heard: its state is shown again.
            MonsterSnapshot after = Free();
            Assert.AreEqual(PullChange.None, forecast.Reconcile(in after, 0f, Release, true, now, now + 0.05));
            Assert.AreEqual(PullStage.None, forecast.Stage);
            Assert.AreEqual(0, forecast.RollBacks);
        }

        [Test]
        public void CancelKeyBeforeFull_PullEndsHereAtOnce()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 20);

            now += Frame;
            Assert.AreEqual(PullChange.LetGo, forecast.Advance(now, FrameSeconds, true, true));
        }

        [Test]
        public void KeyLetGoWithTheGaugeFull_WaitsForTheHost()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 61);

            now += Frame;
            PullChange change = forecast.Advance(now, FrameSeconds, false, false);

            Assert.AreEqual(PullChange.None, change);
            Assert.AreEqual(PullStage.Pulling, forecast.Stage);
            Assert.AreEqual(1f, forecast.Progress(now), Tolerance);

            MonsterSnapshot host = Holding(Building);
            Assert.AreEqual(PullChange.HandedOver, forecast.Reconcile(in host, 0f, Press, true, now - 0.05, now));
        }

        [Test]
        public void NoWordFromTheHostForASecond_RolledBack()
        {
            PullForecast forecast = Pressed();
            double now = PressedAt;
            PullChange last = PullChange.None;
            int frames = (int)((PullForecast.UnansweredSeconds / FrameSeconds) + 3);
            for (int i = 0; i < frames && last == PullChange.None; i++)
            {
                now += Frame;
                last = forecast.Advance(now, FrameSeconds, true, false);
            }

            Assert.AreEqual(PullChange.RolledBack, last);
            Assert.AreEqual(PullStage.None, forecast.Stage);
            Assert.Greater(now - PressedAt, PullForecast.UnansweredSeconds - 0.02);
        }

        [Test]
        public void PullTheHostStartedUnforeseen_IsTakenOver_AheadByTheWayBack()
        {
            var forecast = new PullForecast();
            const double Now = 20d;
            const double Lead = 0.1;

            // The state stands for a moment 0.1 s ago and shows the gauge at 0.4.
            MonsterSnapshot host = Pulling(Building, 0.4f);
            PullChange change = forecast.Reconcile(in host, PullSeconds, Press, true, Now - Lead, Now);

            Assert.AreEqual(PullChange.None, change);
            Assert.AreEqual(PullStage.Pulling, forecast.Stage);
            Assert.IsTrue(forecast.Confirmed);
            Assert.AreEqual(Building, forecast.Building);
            Assert.AreEqual(0.4f + (float)(Lead / PullSeconds), forecast.Progress(Now), Tolerance);
        }

        [Test]
        public void Snack_TakenOverFromTheHost_FillsWithNoKeyHeld_AndEndsWhenEaten()
        {
            var forecast = new PullForecast();
            const double Now = 20d;
            const float EatSeconds = 0.8f;
            MonsterSnapshot host = Free();
            host.Action = (byte)MonsterAction.Eating;
            host.GrabProgress = 0.25f;

            forecast.Reconcile(in host, EatSeconds, Press, true, Now - 0.05, Now);
            Assert.AreEqual(MonsterAction.Eating, forecast.Action);

            double now = Now + Frame;
            Assert.AreEqual(PullChange.None, forecast.Advance(now, FrameSeconds, false, false), "eating needs no key held");
            Assert.AreEqual(PullStage.Pulling, forecast.Stage);
            MonsterSnapshot drawn = host;
            forecast.Apply(ref drawn, now);
            Assert.AreEqual((byte)MonsterAction.Eating, drawn.Action);
            Assert.AreEqual(MonsterState.NoBuilding, drawn.Grabbing);
            Assert.AreEqual(0.25f + (float)((0.05 + Frame) / EatSeconds), drawn.GrabProgress, Tolerance);

            MonsterSnapshot done = Free();
            Assert.AreEqual(PullChange.HandedOver, forecast.Reconcile(in done, 0f, (ushort)(Press + 5), true, now, now + 0.7));
            Assert.AreEqual(0, forecast.RollBacks);
        }

        [Test]
        public void Pulling_IsDrawnOnTheMonster_WithTheGaugeOfThisFrame()
        {
            PullForecast forecast = Pressed();
            double now = Hold(forecast, PressedAt, 30);
            MonsterSnapshot drawn = Free();

            forecast.Apply(ref drawn, now);

            Assert.AreEqual((byte)MonsterAction.Grabbing, drawn.Action);
            Assert.AreEqual(Building, drawn.Grabbing);
            Assert.AreEqual(MonsterState.NoTank, drawn.GrabTank);
            Assert.AreEqual((float)(30 * Frame) / PullSeconds, drawn.GrabProgress, Tolerance);
            Assert.AreEqual((byte)MonsterAction.Grabbing, forecast.ActionOf(Free()), "the monster stands still from the press on");
        }

        [Test]
        public void HostBrokeThePullOff_SaidInAnEvent_ForecastEnds()
        {
            PullForecast forecast = Pressed();
            Hold(forecast, PressedAt, 10);

            forecast.EndedByHost();

            Assert.AreEqual(PullStage.None, forecast.Stage);
            Assert.AreEqual(1, forecast.RollBacks);
        }

        [Test]
        public void Covers_HoldsAcrossTheWrapOfTheSequence()
        {
            Assert.IsTrue(PullForecast.Covers(40, 40));
            Assert.IsTrue(PullForecast.Covers(41, 40));
            Assert.IsFalse(PullForecast.Covers(39, 40));
            Assert.IsTrue(PullForecast.Covers(2, 65534), "past the wrap");
            Assert.IsFalse(PullForecast.Covers(65534, 2));
        }
    }
}
