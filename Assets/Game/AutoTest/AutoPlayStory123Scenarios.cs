#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// <c>hit-signs</c> (story 123, the feedback session's 2026-12-07 items 5 and 7, "내가 머에 맞았고 이런게 좀 덜
    /// 명확한 느낌"): a blow on the player puts a mark on the side it came from (right of the screen from the right,
    /// the bottom from behind), which follows the view as it turns, and brings the screen's border up red, heavier
    /// for a heavier blow; a patrol tank's shell gets "BANG!" and a number; the colour assist makes both violet and
    /// reduced motion keeps the mark from popping and the border fainter; in the sea a number comes up each second,
    /// with no word and no mark; and no spray shoots up off the wave's crest any more, only at the feet of a monster
    /// in the water. A picture of each.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const float HitSignAside = 8f;
        const float HitSignBehind = 20f;
        const float HitSignLightBlow = 10f;
        const float HitSignHeavyBlow = 35f;
        const float HitSignShell = 12f;
        const float HitSignDegreeSlack = 12f;
        const float HitSignTurn = 90f;

        // Spray at the feet starts at the water's level (1.4 m); the crest's started 22 m up.
        const float HitSignCrestHeight = 10f;

        // The first rise is done and the second not begun: the water's edge stands still.
        const float HitSignSeaStill = 65f;
        const float HitSignInTheWater = 15f;
        const float HitSignFromTheEdge = 20f;

        int _seaHurtsMine;
        int _seaHurtsTheirs;

        void RecordSeaHurt(SimEvent simEvent)
        {
            if (simEvent.Kind != SimEventKind.SeaHurt)
            {
                return;
            }

            if (simEvent.Monster == View.LocalSlot)
            {
                _seaHurtsMine++;
            }
            else
            {
                _seaHurtsTheirs++;
            }
        }

        /// <summary>Strikes the player from a point and waits for the mark; false when none came up.</summary>
        IEnumerator StrikeFrom(Vector2 from, Vector2 stand, float damage, string label)
        {
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            SimMe.Health = Flow.Config.MaxHealth;
            SimMe.Position = stand;
            SimMe.Knockback = Vector2.zero;
            Place(1 - mine, from, (stand - from).normalized);

            // The mark points at where the opponent is drawn, which follows the rules a moment behind.
            yield return WaitSeconds(0.5f);
            int before = Ui.HitSignsShown;
            sim.StrikeForTesting(mine, 1 - mine, damage);
            yield return WaitUntil(() => Ui.HitSignsShown > before, 2f, "a mark came up for " + label);
        }

        IEnumerator HitSignsScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            bool assist = Flow.Settings.ColorAssist;
            bool reduced = SignMotion.Reduced;
            Flow.Settings.ColorAssist = false;
            SignMotion.Reduced = false;
            _seaHurtsMine = 0;
            _seaHurtsTheirs = 0;
            View.EventRaised += RecordSeaHurt;
            yield return StandInTheOpen();
            Vector2 stand = SimMe.Position;
            Vector2 ahead = Ahead();
            var right = new Vector2(ahead.y, -ahead.x);
            Vector2 reach = GameUI.HitSignReachForTesting;

            // A light blow from the right: the mark at the right of the screen, the border up but not at its heaviest.
            yield return StrikeFrom(stand + (right * HitSignAside), stand, HitSignLightBlow, "a blow from the right");
            float bearing = Ui.LastHitSignBearing;
            Vector2 place = Ui.LastHitSignPlace;
            float lightSize = Ui.LastHitSignSize;
            float lightPeak = Ui.LastHitBorderPeak;
            Log("[hit-signs] from the right: bearing " + bearing.ToString("F1") + ", place " + place + ", size " + lightSize.ToString("F2")
                + " drawn " + Ui.LastHitSignDrawn.ToString("F2") + ", border " + lightPeak.ToString("F2") + " now " + Ui.HitBorderAlpha.ToString("F2"));
            Check(Mathf.Abs(Mathf.DeltaAngle(90f, bearing)) < HitSignDegreeSlack, "a blow from the right is to the right: " + bearing.ToString("F1"));
            Check(place.x > reach.x * 0.9f && Mathf.Abs(place.y) < reach.y * 0.3f, "its mark is at the right of the screen: " + place);
            Check(Ui.LastHitSignDrawn > lightSize * 1.05f, "the mark pops: drawn " + Ui.LastHitSignDrawn.ToString("F2") + " of " + lightSize.ToString("F2"));
            Check(lightPeak > HitSigns.BorderLightest && lightPeak < HitSigns.BorderHeaviest && Ui.HitBorderAlpha > 0f, "the border is up, light: " + lightPeak.ToString("F2"));
            Check(SameColour(Ui.LastHitSignColour, HitNumbers.TakenColour) && SameColour(Ui.HitBorderColour, HitNumbers.TakenColour), "the mark and the border are red");
            yield return Screenshot("01-hit-from-the-right");

            // The view turns to the blow while its mark is up: the mark goes to the top.
            yield return StrikeFrom(stand + (right * HitSignAside), stand, HitSignLightBlow, "a blow from the right, before turning");
            _lookBurst = new Vector2(HitSignTurn, 0f) / Flow.LocalInput.MouseSensitivity;
            float nearest = 180f;
            float until = Time.realtimeSinceStartup + (HitSigns.Seconds * 0.8f);
            while (Time.realtimeSinceStartup < until && Ui.VisibleHitSigns > 0)
            {
                nearest = Mathf.Min(nearest, Mathf.Abs(Mathf.DeltaAngle(0f, Ui.LastHitSignBearing)));
                yield return null;
            }

            Log("[hit-signs] turned to the blow: the mark came within " + nearest.ToString("F1") + " degrees of ahead");
            Check(nearest < HitSignDegreeSlack, "the mark follows the view to the top as it turns to the blow: " + nearest.ToString("F1"));
            yield return StandInTheOpen(ahead);
            yield return WaitSeconds(HitSigns.Seconds);

            // A heavy blow from behind: the mark at the bottom, larger, the border at its heaviest.
            yield return StrikeFrom(stand - (ahead * HitSignBehind), stand, HitSignHeavyBlow, "a heavy blow from behind");
            bearing = Ui.LastHitSignBearing;
            place = Ui.LastHitSignPlace;
            Log("[hit-signs] from behind: bearing " + bearing.ToString("F1") + ", place " + place + ", size " + Ui.LastHitSignSize.ToString("F2") + ", border " + Ui.LastHitBorderPeak.ToString("F2"));
            Check(Mathf.Abs(Mathf.DeltaAngle(180f, bearing)) < HitSignDegreeSlack, "a blow from behind is behind: " + bearing.ToString("F1"));
            Check(place.y < -reach.y * 0.9f && Mathf.Abs(place.x) < reach.x * 0.3f, "its mark is at the bottom of the screen: " + place);
            Check(Ui.LastHitSignSize > lightSize * 1.2f, "a heavier blow's mark is larger: " + Ui.LastHitSignSize.ToString("F2") + " over " + lightSize.ToString("F2"));
            Check(Mathf.Abs(Ui.LastHitBorderPeak - HitSigns.BorderHeaviest) < 0.01f, "and its border the heaviest: " + Ui.LastHitBorderPeak.ToString("F2"));
            yield return Screenshot("02-hit-hard-from-behind");
            yield return WaitSeconds(HitSigns.Seconds);

            // A patrol tank's shell from the left: "BANG!", a number, the mark at the left and the border.
            SimMe.Health = game.MaxHealth;
            Place(theirs, stand + (ahead * HitSignBehind), -ahead);
            yield return WaitSeconds(0.3f);
            int words = Ui.HitWordsShown;
            int marks = Ui.HitSignsShown;
            int borders = Ui.HitBordersShown;
            Check(sim.ApplyHazardHit(mine, HitSignShell, stand - (right * HitSignAside)), "a shell lands on the player");
            yield return WaitUntil(() => Ui.HitWordsShown > words, 2f, "a word came up for the shell");
            bearing = Ui.LastHitSignBearing;
            Log("[hit-signs] a shell: word '" + Ui.LastHitWord + "', number '" + Ui.LastPopupText + "', bearing " + bearing.ToString("F1") + ", marks " + (Ui.HitSignsShown - marks));
            Check(Ui.LastHitWord == Strings.HitWord(HitKind.Shell), "a patrol tank's shell says " + Strings.HitWord(HitKind.Shell) + ": '" + Ui.LastHitWord + "'");
            Check(Ui.LastPopupText == "-" + Mathf.CeilToInt(HitSignShell) && SameColour(Ui.LastHitNumberColour, HitNumbers.TakenColour), "with its number in red: '" + Ui.LastPopupText + "'");
            Check(Ui.HitSignsShown == marks + 1 && Mathf.Abs(Mathf.DeltaAngle(-90f, bearing)) < HitSignDegreeSlack, "its mark is to the left, where it landed: " + bearing.ToString("F1"));
            Check(Ui.HitBordersShown == borders + 1, "and the border comes up");
            yield return Screenshot("03-patrol-shell-from-the-left");
            yield return WaitSeconds(HitSigns.Seconds);

            // A shell on the opponent: the word and the number, but no mark and no border on this screen.
            words = Ui.HitWordsShown;
            marks = Ui.HitSignsShown;
            borders = Ui.HitBordersShown;
            Check(sim.ApplyHazardHit(theirs, HitSignShell, SimFoe.Position + (right * HitSignAside)), "a shell lands on the opponent");
            yield return WaitUntil(() => Ui.HitWordsShown > words, 2f, "a word came up for the shell on the opponent");
            yield return WaitSeconds(0.1f);
            Check(Ui.HitSignsShown == marks && Ui.HitBordersShown == borders, "a blow on another brings no mark and no border here");
            Check(SameColour(Ui.LastHitNumberColour, HitNumbers.OthersColour), "and its number is white");
            yield return Screenshot("04-shell-on-the-opponent");
            yield return WaitSeconds(HitSigns.Seconds);

            // The colour assist: violet, as the number of a blow taken.
            Flow.Settings.ColorAssist = true;
            yield return StrikeFrom(stand + (right * HitSignAside), stand, HitSignLightBlow, "a blow with the colour assist on");
            Check(SameColour(Ui.LastHitSignColour, HitNumbers.TakenAssistedColour) && SameColour(Ui.HitBorderColour, HitNumbers.TakenAssistedColour),
                "with the colour assist the mark and the border are violet: " + Ui.LastHitSignColour + " " + Ui.HitBorderColour);
            yield return Screenshot("05-colour-assist-violet");
            Flow.Settings.ColorAssist = false;
            yield return WaitSeconds(HitSigns.Seconds);

            // Reduced motion: the mark comes up at its size, and the border at its still share.
            SignMotion.Reduced = true;
            yield return StrikeFrom(stand + (right * HitSignAside), stand, HitSignHeavyBlow, "a blow with reduced motion");
            Log("[hit-signs] reduced motion: drawn " + Ui.LastHitSignDrawn.ToString("F2") + " of " + Ui.LastHitSignSize.ToString("F2") + ", border " + Ui.LastHitBorderPeak.ToString("F2"));
            Check(Ui.LastHitSignSize > 0f && Mathf.Abs(Ui.LastHitSignDrawn - Ui.LastHitSignSize) < 0.001f, "with reduced motion the mark does not pop");
            Check(Mathf.Abs(Ui.LastHitBorderPeak - (HitSigns.BorderHeaviest * HitSigns.BorderStillShare)) < 0.01f, "and the border is fainter: " + Ui.LastHitBorderPeak.ToString("F2"));
            yield return Screenshot("06-reduced-motion");
            SignMotion.Reduced = false;
            yield return WaitSeconds(HitSigns.Seconds);

            // In the sea: a number each second for everyone in it, and for the player the faintest border; no word, no mark.
            SimMe.Health = game.MaxHealth;
            SimFoe.Health = game.MaxHealth;
            sim.SetSecondsLeft(HitSignSeaStill);
            yield return WaitSeconds(0.6f);
            Vector2 center = sim.Sea.Center;

            // Out of the dry circle on the side of the arena's middle, so there is city under the water there.
            Vector2 outward = center.sqrMagnitude > 1f ? -center.normalized : Vector2.right;
            Vector2 wet = center + (outward * (sim.Sea.Radius + HitSignInTheWater));
            SimMe.Position = wet;
            Place(theirs, wet - (outward * (HitSignInTheWater * 0.5f)), outward);
            AimAt(center);
            yield return WaitSeconds(0.3f);
            Check(!sim.Sea.IsDry(SimMe.Position) && !sim.Sea.IsDry(SimFoe.Position), "both stand in the water");
            words = Ui.HitWordsShown;
            marks = Ui.HitSignsShown;
            int mineBefore = _seaHurtsMine;
            int theirsBefore = _seaHurtsTheirs;
            yield return WaitSeconds(game.SeaHurtNoteSeconds * 2.5f);
            int told = _seaHurtsMine - mineBefore;
            Log("[hit-signs] in the sea " + (game.SeaHurtNoteSeconds * 2.5f).ToString("F1") + " s: told " + told + " times (the opponent " + (_seaHurtsTheirs - theirsBefore) + "), number '" + Ui.LastPopupText + "'");
            Check(told >= 2 && told <= 3, "the player is told what the sea took each second: " + told);
            Check(_seaHurtsTheirs - theirsBefore >= 2, "and so is the opponent in it: " + (_seaHurtsTheirs - theirsBefore));
            Check(Ui.LastPopupText == "-" + Mathf.RoundToInt(game.SeaDamagePerSecond * game.SeaHurtNoteSeconds), "the number is what a second in the sea takes: '" + Ui.LastPopupText + "'");
            Check(Ui.HitWordsShown == words && Ui.HitSignsShown == marks, "the sea brings no word and no mark");
            mineBefore = _seaHurtsMine;
            borders = Ui.HitBordersShown;
            yield return WaitUntil(() => _seaHurtsMine > mineBefore, 3f, "the next number from the sea");
            Check(Ui.HitBordersShown > borders && Mathf.Abs(Ui.LastHitBorderPeak - HitSigns.BorderLightest) < 0.01f, "with the faintest border: " + Ui.LastHitBorderPeak.ToString("F2"));
            yield return Screenshot("07-in-the-sea-a-number");

            // No spray shoots up off the crest near the player; a monster in the water still splashes at its feet.
            SimMe.Health = game.MaxHealth;
            SimFoe.Health = game.MaxHealth;
            sim.SetSecondsLeft(HitSignSeaStill);
            ParticleFx particles = View.Sea.Particles;
            particles.ResetSplashesForTesting();
            yield return WaitSeconds(1.5f);
            Log("[hit-signs] in the water: " + particles.SplashesForTesting + " splashes, the highest from " + particles.HighestSplashForTesting.ToString("F1") + " m");
            Check(particles.SplashesForTesting > 0, "a monster in the water splashes at its feet: " + particles.SplashesForTesting);
            Check(particles.HighestSplashForTesting < HitSignCrestHeight, "and nothing shoots up off the crest beside it: " + particles.HighestSplashForTesting.ToString("F1") + " m");

            sim.SetSecondsLeft(HitSignSeaStill);
            SimMe.Position = center + (outward * (sim.Sea.Radius - HitSignFromTheEdge));
            Place(theirs, center, outward);
            Vector2 crest = center + (outward * sim.Sea.Radius);
            float lookHeight = _lookHeight;
            _lookHeight = HitSignCrestHeight;
            AimAt(crest);
            yield return WaitForViewTurned(crest, SimMe.Position, 0.8f);
            float fromEdge = sim.Sea.Radius - (SimMe.Position - center).magnitude;
            Vector3 looks = View.MainCamera.transform.forward;
            float toTheCrest = Vector2.Dot(new Vector2(looks.x, looks.z).normalized, outward);
            Log("[hit-signs] by the crest: " + fromEdge.ToString("F0") + " m inside the edge at " + SimMe.Position + ", the sea round " + center + " to " + sim.Sea.Radius.ToString("F0")
                + " m (drawn " + View.Sea.ShownRadius.ToString("F0") + " m), looking " + toTheCrest.ToString("F2") + " of the way at it");
            Check(toTheCrest > 0.9f, "the view looks at the crest: " + toTheCrest.ToString("F2"));
            Check(sim.Sea.IsDry(SimMe.Position) && sim.Sea.IsDry(SimFoe.Position) && fromEdge < HitSignFromTheEdge * 2f,
                "both stand dry, the player " + fromEdge.ToString("F0") + " m inside the water's edge");
            particles.ResetSplashesForTesting();
            yield return WaitSeconds(2f);
            Log("[hit-signs] dry by the crest: " + particles.SplashesForTesting + " splashes");
            Check(particles.SplashesForTesting == 0, "no spray off the crest by a dry monster: " + particles.SplashesForTesting);
            yield return Screenshot("08-by-the-crest-no-fountain");
            _lookHeight = lookHeight;

            Flow.Settings.ColorAssist = assist;
            SignMotion.Reduced = reduced;
            View.EventRaised -= RecordSeaHurt;
            _lookTarget = null;
        }
    }
}
#endif
