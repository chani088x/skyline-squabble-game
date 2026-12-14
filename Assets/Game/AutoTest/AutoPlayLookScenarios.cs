#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The graphics polish (design/plans/2026-12-04-graphics-polish.md): the same pictures before and after a change
    /// of light, colour, material or effects, to be laid side by side. <c>look</c>: the city down a long road and both
    /// monsters close, by day and by night, at high quality and then at the phone's low quality. The pictures are
    /// named with <c>--look</c> (default "look"), so a run before and a run after can share a folder.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // Where the pictures are taken: on the long road through the middle, looking along it.
        const float LookAlong = -36f;
        const float LookFoeAhead = 7f;
        const float LookHold = 1.2f;

        // Story 107: each effect is set off this far down the road in front of the player and this far to its side,
        // clear of the monster, pictured this long after, then given this long to clear before the next.
        const float FxAhead = 12f;
        const float FxSide = 3.5f;
        const float FxPictureDelay = 0.18f;
        const float FxClear = 2.2f;

        IEnumerator LookScenario()
        {
            yield return StartPassiveSingle();
            Flow.Config.GroundItemMax = 0;
            if (Flow.Defence != null)
            {
                Flow.Defence.BlindForTesting = true;
            }

            string name = Arg("--look") ?? "look";
            Vector2 stand = RoadPoint(LookAlong);
            Vector2 along = new Vector2(1f, 0f);
            Vector2 away = stand - (along * 40f);
            int shot = 1;
            foreach (int quality in new[] { 2, 0 })
            {
                Flow.Settings.Quality = quality;
                Flow.ApplySettings();
                string level = quality == 2 ? "high" : "low";
                Sky.SettleForTesting();

                // The city down the road, the opponent out of the way.
                AimAt(stand + (along * 120f));
                yield return HoldBoth(stand, away, LookHold);
                yield return Screenshot(name + "-" + shot++.ToString("00") + "-city-day-" + level);

                // Both monsters close, the opponent facing the player.
                Vector2 foe = stand + (along * LookFoeAhead);
                AimAt(foe);
                yield return HoldTwo(View.LocalSlot, stand, 1 - View.LocalSlot, foe, LookHold);
                yield return Screenshot(name + "-" + shot++.ToString("00") + "-monsters-day-" + level);
            }

            _lookTarget = null;
        }

        /// <summary>
        /// The cartoon effects (story 107): a building's landing, dust, smoke and a splash, each set off on the road in
        /// front of the player at noon and pictured a moment later, at high quality and then at the phone's low
        /// quality. Named with <c>--look</c> (default "fx") like <c>look</c>'s pictures.
        /// </summary>
        IEnumerator LookFxScenario()
        {
            yield return StartPassiveSingle();
            Flow.Config.GroundItemMax = 0;
            if (Flow.Defence != null)
            {
                Flow.Defence.BlindForTesting = true;
            }

            string name = Arg("--look") ?? "fx";
            Vector2 stand = RoadPoint(LookAlong);
            Vector2 along = new Vector2(1f, 0f);
            Vector2 away = stand - (along * 40f);
            Vector2 spot = stand + (along * FxAhead) + (new Vector2(0f, 1f) * FxSide);
            Vector3 ground = new Vector3(spot.x, 0.3f, spot.y);
            var effects = new (string What, System.Action Fire)[]
            {
                ("landing", () => Particles.Impact(ground, 2)),
                ("dust", () => Particles.Dust(ground, 12, 1.5f)),
                ("smoke", () => Particles.Smoke(ground + Vector3.up, 10, 3f)),
                ("splash", () => Particles.Splash(ground, 1.6f)),
            };

            int shot = 1;
            foreach (int quality in new[] { 2, 0 })
            {
                Flow.Settings.Quality = quality;
                Flow.ApplySettings();
                string level = quality == 2 ? "high" : "low";
                Sky.SettleForTesting();
                AimAt(spot);
                yield return HoldBoth(stand, away, LookHold);
                foreach ((string what, System.Action fire) in effects)
                {
                    int before = Particles.AliveBurstParticles;
                    fire();
                    yield return WaitSeconds(FxPictureDelay);
                    Check(Particles.AliveBurstParticles > before, "the " + what + " shows pieces at " + level + " quality: " + before + " to " + Particles.AliveBurstParticles);
                    yield return Screenshot(name + "-" + shot++.ToString("00") + "-" + what + "-" + level);
                    yield return HoldBoth(stand, away, FxClear);
                }
            }

            _lookTarget = null;
        }
    }
}
#endif
