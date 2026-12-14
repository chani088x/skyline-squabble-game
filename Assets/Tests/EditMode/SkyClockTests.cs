using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 115 (the user, 2026-12-06: "항상 낮으로"): a match is drawn on a clear morning that never changes, reached
    /// on the way in by running the hours on rather than jumping; outside a match the hours still run on, so the lobby
    /// keeps its evening and its night.
    /// </summary>
    public sealed class SkyClockTests
    {
        const float Frame = 1f / 60f;

        /// <summary>How long it takes to settle into a match: the run on to its hour and a little more.</summary>
        const float SettleSeconds = SkyClock.LapseSeconds + 0.5f;

        /// <summary>Hours apart on the clock face, the short way round.</summary>
        static float HoursApart(float a, float b)
        {
            return Mathf.Abs(Mathf.Repeat(a - b + 12f, 24f) - 12f);
        }

        /// <summary>Runs the clock for <paramref name="seconds"/> a frame at a time; how many frames it said the sky must be drawn again.</summary>
        static int Run(SkyClock clock, float seconds, bool inMatch, out float biggestStep)
        {
            int redraws = 0;
            biggestStep = 0f;
            for (float time = 0f; time < seconds; time += Frame)
            {
                float before = clock.Hour;
                redraws += clock.Advance(Frame, inMatch) ? 1 : 0;
                biggestStep = Mathf.Max(biggestStep, HoursApart(clock.Hour, before));
            }

            return redraws;
        }

        static int Run(SkyClock clock, float seconds, bool inMatch)
        {
            return Run(clock, seconds, inMatch, out _);
        }

        [Test]
        public void InAMatch_TenMinutes_HoldsTheMatchHourAndDrawsNothingMore()
        {
            // Arrange: a match entered from the lobby's night.
            var clock = new SkyClock(22f);
            Run(clock, SettleSeconds, true);

            // Act
            int redraws = Run(clock, 600f, true);

            // Assert
            Assert.That(clock.Hour, Is.EqualTo(SkyClock.MatchHour));
            Assert.That(redraws, Is.EqualTo(0), "nothing about the sky changes once the match has its hour");
        }

        [Test]
        public void EnteringAMatch_RunsOnToTheMatchHour_WithoutAJump()
        {
            // Arrange
            var clock = new SkyClock(22f);

            // Act
            Run(clock, SettleSeconds, true, out float biggestStep);

            // Assert
            Assert.That(clock.Hour, Is.EqualTo(SkyClock.MatchHour));
            Assert.That(clock.Lapsing, Is.False);
            Assert.That(biggestStep, Is.LessThan(1.5f), "the hours run on over a few seconds, never in one frame");
        }

        [Test]
        public void EnteringAMatch_AtTheMatchHourAlready_StaysThere()
        {
            // Arrange
            var clock = new SkyClock(SkyClock.MatchHour);

            // Act
            clock.Advance(Frame, true);

            // Assert
            Assert.That(clock.Hour, Is.EqualTo(SkyClock.MatchHour));
            Assert.That(clock.Lapsing, Is.False);
        }

        [Test]
        public void OutsideAMatch_TheHoursRunOn()
        {
            // Arrange
            var clock = new SkyClock(SkyClock.MatchHour);

            // Act
            Run(clock, 60f, false);

            // Assert
            Assert.That(clock.Hour, Is.EqualTo(SkyClock.MatchHour + (60f * SkyClock.HoursPerSecond)).Within(0.02f));
        }

        [Test]
        public void LeavingAMatch_TheHoursRunOnFromTheMatchHour()
        {
            // Arrange
            var clock = new SkyClock(22f);
            Run(clock, SettleSeconds, true);

            // Act
            Run(clock, 30f, false);

            // Assert
            Assert.That(clock.Hour, Is.EqualTo(SkyClock.MatchHour + (30f * SkyClock.HoursPerSecond)).Within(0.02f));
        }

        [Test]
        public void InAMatch_AnHourSetForATest_GoesBackToTheMatchHour()
        {
            // Arrange
            var clock = new SkyClock(SkyClock.MatchHour);
            Run(clock, SettleSeconds, true);
            clock.Set(23f, true);

            // Act
            bool redraw = clock.Advance(Frame, true);

            // Assert
            Assert.That(redraw, Is.True);
            Assert.That(clock.Hour, Is.EqualTo(SkyClock.MatchHour), "no night in a match");
        }

        [Test]
        public void FrozenOutsideAMatch_TheHourHolds()
        {
            // Arrange
            var clock = new SkyClock(SkyClock.MatchHour);
            clock.Set(18.8f, true);

            // Act
            bool redraw = clock.Advance(1f, false);

            // Assert
            Assert.That(redraw, Is.False);
            Assert.That(clock.Hour, Is.EqualTo(18.8f).Within(0.0001f));
        }

        [Test]
        public void MatchSky_IsAClearMorning()
        {
            // Act
            EnvironmentDirector.SkyLook look = EnvironmentDirector.Look(SkyClock.MatchHour);

            // Assert: the day's light, no night glow, the clear day's fog, the sun sixty degrees up.
            Assert.That(look.Glow, Is.EqualTo(0f));
            Assert.That(look.SceneShade, Is.EqualTo(Vector3.zero));
            Assert.That(look.FogStart, Is.EqualTo(170f));
            Assert.That(look.FogEnd, Is.EqualTo(1250f));
            Assert.That(look.SunIntensity, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(look.ShadowStrength, Is.EqualTo(1f).Within(0.0001f));
            Assert.That((look.SunRotation * Vector3.forward).y, Is.EqualTo(-Mathf.Sin(60f * Mathf.Deg2Rad)).Within(0.001f));
        }

        [Test]
        public void MatchSky_TenMinutesOn_LooksTheSame()
        {
            // Arrange
            var clock = new SkyClock(21.5f);
            Run(clock, SettleSeconds, true);
            EnvironmentDirector.SkyLook first = EnvironmentDirector.Look(clock.Hour);

            // Act
            Run(clock, 600f, true);
            EnvironmentDirector.SkyLook later = EnvironmentDirector.Look(clock.Hour);

            // Assert
            Assert.That(later.SunRotation, Is.EqualTo(first.SunRotation), "the sun");
            Assert.That(later.Fog, Is.EqualTo(first.Fog), "the fog's colour");
            Assert.That(later.SkyShade, Is.EqualTo(first.SkyShade), "the sky");
            Assert.That(later.SkyAdd, Is.EqualTo(first.SkyAdd), "the sky's tint");
            Assert.That(later.Ambient, Is.EqualTo(first.Ambient), "the ambient light");
        }
    }
}
