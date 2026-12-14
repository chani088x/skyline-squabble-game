using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 126: the map's introduction. Before the first round of a match the countdown is longer by the turn round
    /// the city and the Ferris wheel's picture; the rounds after it and a rematch have none; alone it can be skipped.
    /// The camera's places and the screen's clock are plain arithmetic, checked here without a screen.
    /// </summary>
    public sealed class MapIntroTests : SimulationTestBase
    {
        const float CitySeconds = 3f;
        const float GimmickSeconds = 2f;
        const float CountSeconds = 3f;
        const float Near = 0.001f;
        const float NearMetres = 0.01f;
        const float NearDegrees = 0.05f;

        // The turn's camera.
        const float EyeDistance = 175f;
        const float EyeHeight = 72f;
        const float FullTurn = 360f;
        const float PartTurn = 120f;

        // The wheel's camera.
        const float GimmickDistance = 60f;
        const float GimmickLift = 8f;
        const float GimmickPush = 0.25f;

        // A screen's clock.
        const float Frame = 1f / 60f;
        const float Lead = 0.1f;

        // The city's wheel: out to the east and north, its plane running north.
        static readonly Vector2 WheelHome = new Vector2(120f, 80f);
        static readonly Vector2 WheelPlane = Vector2.up;
        static readonly Vector3 Axle = new Vector3(120f, 24f, 80f);

        [SetUp]
        public void SetTheIntroduction()
        {
            Config.CountdownSeconds = CountSeconds;
            Config.MapIntroLeadSeconds = 0f;
            Config.MapIntroCitySeconds = CitySeconds;
            Config.MapIntroGimmickSeconds = GimmickSeconds;
            Config.MapIntroTurnDegrees = FullTurn;
            Config.MapIntroEyeDistance = EyeDistance;
            Config.MapIntroEyeHeight = EyeHeight;
            Config.MapIntroGimmickDistance = GimmickDistance;
            Config.MapIntroGimmickLift = GimmickLift;
            Config.MapIntroGimmickPush = GimmickPush;
        }

        GameSimulation NewMatch(bool wheel = false)
        {
            Config.FerrisWheel = wheel;
            Sim = new GameSimulation(Config);
            return Sim;
        }

        static float BearingOf(Vector3 eye)
        {
            return Mathf.Atan2(eye.x, eye.z) * Mathf.Rad2Deg;
        }

        static void AssertSame(Vector2 actual, Vector2 expected, string what = null)
        {
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(Near), (what ?? "the way") + ": " + actual.ToString("F3") + " for " + expected.ToString("F3"));
        }

        [Test]
        public void FirstRound_AskedForTheIntroduction_CountsItBeforeTheCountdown()
        {
            // Arrange
            GameSimulation sim = NewMatch();

            // Act
            bool begun = sim.BeginMatch(true);

            // Assert
            Assert.That(begun, Is.True);
            Assert.That(sim.Phase, Is.EqualTo(MatchPhase.Countdown));
            Assert.That(sim.PhaseTimer, Is.EqualTo(CountSeconds + CitySeconds).Within(Near));
            Assert.That(sim.IntroLeft, Is.EqualTo(CitySeconds).Within(Near));
        }

        [Test]
        public void FirstRound_OnAMapWithAFerrisWheel_ShowsTheWheelToo()
        {
            // Arrange
            GameSimulation sim = NewMatch(wheel: true);

            // Act
            sim.BeginMatch(true);

            // Assert
            Assert.That(sim.Wheel.Phase, Is.EqualTo(WheelPhase.OnStand));
            Assert.That(sim.IntroLeft, Is.EqualTo(CitySeconds + GimmickSeconds).Within(Near));
        }

        [Test]
        public void FirstRound_NotAsked_HasOnlyTheCountdown()
        {
            // Arrange
            GameSimulation sim = NewMatch(wheel: true);

            // Act
            sim.BeginMatch();

            // Assert
            Assert.That(sim.PhaseTimer, Is.EqualTo(CountSeconds).Within(Near));
            Assert.That(sim.IntroLeft, Is.EqualTo(0f));
        }

        [Test]
        public void Introduction_RunsOut_ThenTheCountdownThenTheFight()
        {
            // Arrange
            NewMatch().BeginMatch(true);

            // Act & Assert: most of the introduction on, nobody fights yet.
            RunSeconds(CitySeconds - 0.5f);
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Countdown));
            Assert.That(Sim.IntroLeft, Is.GreaterThan(0f));

            // The introduction over, the whole count is still to come.
            RunSeconds(1f);
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Countdown));
            Assert.That(Sim.IntroLeft, Is.EqualTo(0f));
            Assert.That(Sim.PhaseTimer, Is.GreaterThan(CountSeconds - 0.6f));

            // And then the fight.
            RunSeconds(CountSeconds);
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Fighting));
        }

        [Test]
        public void Introduction_WhileItRuns_KeepsTheMonstersWhereTheyStand()
        {
            // Arrange
            NewMatch().BeginMatch(true);
            Vector2 start = Sim.Monsters[0].Position;
            var push = new MonsterInput { Move = Vector2.right, Action = true, Dash = true };

            // Act
            RunSeconds(CitySeconds * 0.5f, push);

            // Assert
            Assert.That(Sim.Monsters[0].Position, Is.EqualTo(start));
        }

        [Test]
        public void SkipIntro_WhileItRuns_LeavesTheWholeCountdown()
        {
            // Arrange
            NewMatch(wheel: true).BeginMatch(true);
            RunSeconds(1f);

            // Act
            bool skipped = Sim.SkipIntro();

            // Assert
            Assert.That(skipped, Is.True);
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Countdown));
            Assert.That(Sim.PhaseTimer, Is.EqualTo(CountSeconds).Within(Near));
            Assert.That(Sim.IntroLeft, Is.EqualTo(0f));
            Assert.That(Sim.SkipIntro(), Is.False, "there is nothing left to skip");
        }

        [Test]
        public void SkipIntro_DuringTheCountOrTheFight_ChangesNothing()
        {
            // Arrange: the count of a round that has no introduction.
            NewMatch().BeginMatch();
            RunSeconds(1f);
            float counting = Sim.PhaseTimer;

            // Act & Assert
            Assert.That(Sim.SkipIntro(), Is.False);
            Assert.That(Sim.PhaseTimer, Is.EqualTo(counting));

            RunSeconds(CountSeconds);
            float fighting = Sim.PhaseTimer;
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Fighting));
            Assert.That(Sim.SkipIntro(), Is.False);
            Assert.That(Sim.PhaseTimer, Is.EqualTo(fighting));
        }

        [Test]
        public void LaterRound_EvenWhenAsked_HasNoIntroduction()
        {
            // Arrange: the first round, with its introduction, fought to its end.
            NewMatch(wheel: true).BeginMatch(true);
            RunSeconds(CitySeconds + GimmickSeconds + CountSeconds + Step);
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Fighting));
            Sim.Monsters[1].Health = 0f;
            RunSeconds(Step);
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Finished));

            // Act: the next round of the set, or a rematch, begins the same way.
            bool begun = Sim.BeginMatch(true);

            // Assert
            Assert.That(begun, Is.True);
            Assert.That(Sim.PhaseTimer, Is.EqualTo(CountSeconds).Within(Near));
            Assert.That(Sim.IntroLeft, Is.EqualTo(0f));
        }

        [Test]
        public void Seconds_AreTheCitysTurnAndTheWheelsPictureWhereThereIsAWheel()
        {
            // Act & Assert
            Assert.That(MapIntro.Seconds(Config, false), Is.EqualTo(CitySeconds).Within(Near));
            Assert.That(MapIntro.Seconds(Config, true), Is.EqualTo(CitySeconds + GimmickSeconds).Within(Near));

            Config.MapIntroCitySeconds = -1f;
            Assert.That(MapIntro.Seconds(Config, true), Is.EqualTo(GimmickSeconds).Within(Near), "a time under nothing counts as none");
        }

        [Test]
        public void Seconds_WithALead_BeginWithTheCameraStandingWhereItsTurnStarts()
        {
            // Arrange: the loading screen lifts over the first moments.
            const float LeadSeconds = 0.5f;
            Config.MapIntroLeadSeconds = LeadSeconds;

            // Act
            float whole = MapIntro.Seconds(Config, true);

            // Assert
            Assert.That(whole, Is.EqualTo(LeadSeconds + CitySeconds + GimmickSeconds).Within(Near));
            Assert.That(MapIntro.ShotAt(whole, Config, true), Is.EqualTo(MapIntroShot.City));
            Assert.That(MapIntro.CityProgress(whole - (LeadSeconds * 0.5f), Config, true), Is.EqualTo(0f), "the turn waits");
            Assert.That(MapIntro.CityProgress(whole - LeadSeconds, Config, true), Is.EqualTo(0f).Within(Near), "and starts when the lead is over");
            Assert.That(MapIntro.CityProgress(whole - LeadSeconds - (CitySeconds * 0.5f), Config, true), Is.EqualTo(0.5f).Within(Near));
            Assert.That(MapIntro.CityProgress(GimmickSeconds, Config, true), Is.EqualTo(1f).Within(Near));
        }

        [Test]
        public void SecondsBefore_OnlyAFirstRoundThatWasAskedForHasAny()
        {
            // Act & Assert
            Assert.That(MapIntro.SecondsBefore(MatchPhase.Waiting, true, Config, true), Is.EqualTo(CitySeconds + GimmickSeconds).Within(Near));
            Assert.That(MapIntro.SecondsBefore(MatchPhase.Waiting, false, Config, true), Is.EqualTo(0f), "not asked for: the training ground");
            Assert.That(MapIntro.SecondsBefore(MatchPhase.Finished, true, Config, true), Is.EqualTo(0f), "the next round, a rematch");
        }

        [Test]
        public void Left_IsWhatTheCountdownsClockHoldsOverTheCount()
        {
            // Act & Assert
            Assert.That(MapIntro.Left(MatchPhase.Countdown, CountSeconds + 2f, Config), Is.EqualTo(2f).Within(Near));
            Assert.That(MapIntro.Left(MatchPhase.Countdown, CountSeconds, Config), Is.EqualTo(0f));
            Assert.That(MapIntro.Left(MatchPhase.Countdown, CountSeconds - 1f, Config), Is.EqualTo(0f));
            Assert.That(MapIntro.Left(MatchPhase.Fighting, Config.MatchSeconds, Config), Is.EqualTo(0f), "the fight's clock is not an introduction");
            Assert.That(MapIntro.Left(MatchPhase.Finished, CountSeconds + 2f, Config), Is.EqualTo(0f));
            Assert.That(MapIntro.Left(MatchPhase.Waiting, CountSeconds + 2f, Config), Is.EqualTo(0f));
        }

        [Test]
        public void ShotAt_TheCityFirst_TheWheelForTheLastOfIt()
        {
            // Act & Assert
            Assert.That(MapIntro.ShotAt(CitySeconds + GimmickSeconds, Config, true), Is.EqualTo(MapIntroShot.City));
            Assert.That(MapIntro.ShotAt(GimmickSeconds + 0.01f, Config, true), Is.EqualTo(MapIntroShot.City));
            Assert.That(MapIntro.ShotAt(GimmickSeconds, Config, true), Is.EqualTo(MapIntroShot.Gimmick));
            Assert.That(MapIntro.ShotAt(0.01f, Config, true), Is.EqualTo(MapIntroShot.Gimmick));
            Assert.That(MapIntro.ShotAt(0f, Config, true), Is.EqualTo(MapIntroShot.None));
            Assert.That(MapIntro.ShotAt(0.01f, Config, false), Is.EqualTo(MapIntroShot.City), "with no wheel it is the city to the end");
        }

        [Test]
        public void Progress_GoesFromNothingToAllOfEachPicture()
        {
            // Act & Assert: the city's turn.
            Assert.That(MapIntro.CityProgress(CitySeconds + GimmickSeconds, Config, true), Is.EqualTo(0f).Within(Near));
            Assert.That(MapIntro.CityProgress((CitySeconds * 0.5f) + GimmickSeconds, Config, true), Is.EqualTo(0.5f).Within(Near));
            Assert.That(MapIntro.CityProgress(GimmickSeconds, Config, true), Is.EqualTo(1f).Within(Near));
            Assert.That(MapIntro.CityProgress(CitySeconds * 0.5f, Config, false), Is.EqualTo(0.5f).Within(Near), "with no wheel the turn runs to the end");
            Assert.That(MapIntro.CityProgress(0f, Config, true), Is.EqualTo(1f), "never past its end");

            // The wheel's picture.
            Assert.That(MapIntro.GimmickProgress(GimmickSeconds, Config), Is.EqualTo(0f).Within(Near));
            Assert.That(MapIntro.GimmickProgress(GimmickSeconds * 0.25f, Config), Is.EqualTo(0.75f).Within(Near));
            Assert.That(MapIntro.GimmickProgress(0f, Config), Is.EqualTo(1f).Within(Near));
        }

        [Test]
        public void Follow_Starting_TakesTheHostsClock()
        {
            // Act & Assert
            Assert.That(MapIntro.Follow(0f, 5f, Frame, Lead), Is.EqualTo(5f));
        }

        [Test]
        public void Follow_BetweenTheHostsWords_RunsDownByItself()
        {
            // Arrange: the host's word is a little old.
            const float Shown = 4.98f;
            const float FromHost = 5f;

            // Act
            float next = MapIntro.Follow(Shown, FromHost, Frame, Lead);

            // Assert
            Assert.That(next, Is.EqualTo(Shown - Frame).Within(Near));
        }

        [Test]
        public void Follow_TheHostStopped_StopsALittleAheadOfIt()
        {
            // Arrange: a game alone, paused, keeps saying the same.
            const float FromHost = 4f;
            float shown = FromHost;

            // Act
            for (int frame = 0; frame < 120; frame++)
            {
                shown = MapIntro.Follow(shown, FromHost, Frame, Lead);
            }

            // Assert
            Assert.That(shown, Is.EqualTo(FromHost - Lead).Within(Near));
        }

        [Test]
        public void Follow_FarFromTheHost_IsBroughtWithinTheLead()
        {
            // Act & Assert
            Assert.That(MapIntro.Follow(5f, 3f, Frame, Lead), Is.EqualTo(3f + Lead).Within(Near), "behind the host");
            Assert.That(MapIntro.Follow(2f, 3f, Frame, Lead), Is.EqualTo(3f - Lead).Within(Near), "ahead of the host");
        }

        [Test]
        public void Follow_TheHostSaysItIsOver_IsOverAtOnce()
        {
            // Act & Assert: skipped, or run out.
            Assert.That(MapIntro.Follow(3f, 0f, Frame, Lead), Is.EqualTo(0f));
        }

        [Test]
        public void Follow_WhileTheHostSaysItRuns_NeverEnds()
        {
            // Arrange: the screen's clock has all but run out, the host's has a moment left.
            float shown = Frame * 0.5f;

            // Act
            shown = MapIntro.Follow(shown, 0.02f, Frame, Lead);

            // Assert
            Assert.That(shown, Is.GreaterThan(0f));
        }

        [TestCase(FullTurn)]
        [TestCase(PartTurn)]
        public void CityEye_ComesTheSetDegreesRoundToItsEnd_AtOneDistanceAndHeight(float turn)
        {
            // Arrange
            Config.MapIntroTurnDegrees = turn;
            const float End = -124f;

            // Act
            Vector3 first = MapIntro.CityEye(0f, End, Config);
            Vector3 half = MapIntro.CityEye(0.5f, End, Config);
            Vector3 last = MapIntro.CityEye(1f, End, Config);

            // Assert
            foreach (Vector3 eye in new[] { first, half, last })
            {
                Assert.That(new Vector2(eye.x, eye.z).magnitude, Is.EqualTo(EyeDistance).Within(NearMetres));
                Assert.That(eye.y, Is.EqualTo(EyeHeight).Within(NearMetres));
            }

            Assert.That(Mathf.DeltaAngle(BearingOf(last), End), Is.EqualTo(0f).Within(NearDegrees));
            Assert.That(Mathf.DeltaAngle(BearingOf(half), End - (turn * 0.5f)), Is.EqualTo(0f).Within(NearDegrees));
            Assert.That(Mathf.DeltaAngle(BearingOf(first), End - turn), Is.EqualTo(0f).Within(NearDegrees));
        }

        [Test]
        public void CityEye_PartWayRoundAFullTurn_IsOnTheOtherSide()
        {
            // Arrange
            const float End = 30f;

            // Act
            Vector3 half = MapIntro.CityEye(0.5f, End, Config);
            Vector3 last = MapIntro.CityEye(1f, End, Config);

            // Assert: half a turn from where it ends.
            Assert.That(Vector3.Dot(new Vector3(half.x, 0f, half.z).normalized, new Vector3(last.x, 0f, last.z).normalized), Is.EqualTo(-1f).Within(Near));
        }

        [Test]
        public void CityEndDegrees_IsAcrossTheMiddleFromTheWheel()
        {
            // Act
            Vector3 eye = MapIntro.CityEye(1f, MapIntro.CityEndDegrees(WheelHome, true), Config);

            // Assert: the camera, the middle and the wheel are in one line, the middle between.
            Assert.That(Vector2.Dot(new Vector2(eye.x, eye.z).normalized, WheelHome.normalized), Is.EqualTo(-1f).Within(Near));
            Assert.That(MapIntro.CityEndDegrees(WheelHome, false), Is.EqualTo(180f), "no wheel: the south side");
            Assert.That(MapIntro.CityEndDegrees(Vector2.zero, true), Is.EqualTo(180f), "a wheel in the middle has no far side");
        }

        [Test]
        public void GimmickSides_TheBestLooksFromTheCitysSide_TheRestMirrorIt()
        {
            // Arrange
            var sides = new Vector2[MapIntro.SideCount];
            var face = new Vector2(-WheelPlane.y, WheelPlane.x);

            // Act
            MapIntro.GimmickSides(WheelHome, WheelPlane, sides);

            // Assert
            foreach (Vector2 side in sides)
            {
                Assert.That(side.magnitude, Is.EqualTo(1f).Within(Near));
                float offFace = Mathf.Min(Vector2.Angle(side, face), Vector2.Angle(side, -face));
                Assert.That(offFace, Is.LessThanOrEqualTo(MapIntro.MostSkewDegrees + NearDegrees), "never nearly edge on");
            }

            Assert.That(Vector2.Dot(sides[0], -WheelHome.normalized), Is.EqualTo(1f).Within(Near), "straight from the middle: that is within the skew");
            AssertSame(sides[1], Vector2.Reflect(sides[0], WheelPlane), "the same off the other way");
            AssertSame(sides[2], -sides[1], "the wheel's other face");
            AssertSame(sides[3], -sides[0]);
        }

        [Test]
        public void GimmickSides_TheMiddleFarOffTheWheelsFace_StopsAtTheMostSkew()
        {
            // Arrange: the middle lies almost along the wheel's plane.
            var home = new Vector2(10f, 120f);
            var sides = new Vector2[MapIntro.SideCount];
            var face = new Vector2(-WheelPlane.y, WheelPlane.x);

            // Act
            MapIntro.GimmickSides(home, WheelPlane, sides);

            // Assert
            Assert.That(Vector2.Angle(sides[0], face), Is.EqualTo(MapIntro.MostSkewDegrees).Within(NearDegrees));
            Assert.That(Vector2.Dot(sides[0], -home), Is.GreaterThan(0f), "still on the middle's side");
        }

        [Test]
        public void GimmickSides_AWheelInTheMiddle_IsSeenFaceOn()
        {
            // Arrange
            var sides = new Vector2[MapIntro.SideCount];
            var face = new Vector2(-WheelPlane.y, WheelPlane.x);

            // Act
            MapIntro.GimmickSides(Vector2.zero, WheelPlane, sides);

            // Assert
            AssertSame(sides[0], face);
        }

        [Test]
        public void GimmickEye_StandsOffTheAxle_AndComesNearerAsThePictureGoesOn()
        {
            // Arrange
            var side = new Vector2(-0.6f, -0.8f);

            // Act
            Vector3 first = MapIntro.GimmickEye(Axle, side, 0f, Config);
            Vector3 last = MapIntro.GimmickEye(Axle, side, 1f, Config);

            // Assert
            Vector3 out0 = first - Axle;
            Vector3 out1 = last - Axle;
            Assert.That(out0.y, Is.EqualTo(GimmickLift).Within(NearMetres));
            Assert.That(out1.y, Is.EqualTo(GimmickLift).Within(NearMetres));
            Assert.That(new Vector2(out0.x, out0.z).magnitude, Is.EqualTo(GimmickDistance).Within(NearMetres));
            Assert.That(new Vector2(out1.x, out1.z).magnitude, Is.EqualTo(GimmickDistance * (1f - GimmickPush)).Within(NearMetres));
            Assert.That(Vector2.Dot(new Vector2(out0.x, out0.z).normalized, side), Is.EqualTo(1f).Within(Near));
        }
    }
}
