#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 122: the Ferris wheel leaves its stand toward the middle of the land whichever way its rider faces, and
    /// it wears out instead of breaking at a count: each building it flattens and each monster it hits takes some
    /// off it, the same monster only after a wait, and a blow on its rider takes twice the blow off it while the
    /// rider stays on. The HUD shows what it can still take where the ticket was.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The gauge against the rules: a byte's step over the wire, and the fill's own rounding.
        const float WheelGaugeSlack = 0.02f;

        // The wheel is back on its stand this soon, so one run rides it three times.
        const float WheelWearRespawnSeconds = 3f;

        // Where the opponent is put in the wheel's way: far ahead for the first hit, close to stay in its reach.
        const float WheelFoeFarAhead = 32f;
        const float WheelFoeCloseAhead = 6f;

        // The blow dealt to the rider; the rider's health is checked against it.
        const float WheelRiderBlow = 10f;

        // How far the hits on the same monster may be off the rules' wait, as the screen sees them.
        const float WheelRehitSlack = 0.1f;

        // The sea side of the stand is this far along its plane, for the aim as the rider gets on.
        const float WheelAimAlong = 60f;

        float _wheelFirstHitAt;
        float _wheelSecondHitAt;
        int _wheelHits;

        void WatchWheelHits(SimEvent simEvent)
        {
            if (simEvent.Kind != SimEventKind.MonsterHit || (HitKind)simEvent.Size != HitKind.Wheel)
            {
                return;
            }

            _wheelHits++;
            if (_wheelHits == 1)
            {
                _wheelFirstHitAt = Time.time;
            }
            else if (_wheelHits == 2)
            {
                _wheelSecondHitAt = Time.time;
            }
        }

        /// <summary>How far the gauge is from what the rules say the wheel can still take.</summary>
        float WheelGaugeOff(GameSimulation sim, GameConfig game)
        {
            return Mathf.Abs(Ui.WheelGaugeFill - Mathf.Clamp01(sim.Wheel.Durability / game.WheelDurability));
        }

        IEnumerator WheelWearScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            float wait = game.WheelRespawnSeconds;
            float buildingWear = game.WheelBuildingWear;
            game.WheelRespawnSeconds = WheelWearRespawnSeconds;
            int broken = 0;
            float why = -1f;
            View.EventRaised += simEvent =>
            {
                if (simEvent.Kind == SimEventKind.WheelBroken)
                {
                    broken++;
                    why = simEvent.Value;
                }
            };
            View.EventRaised += WatchWheelHits;
            SimFoe.Position = new Vector2(-150f, -150f);

            // The sea side of the stand: the way along its plane with less land before the arena's edge.
            Vector2 plane = WheelState.PlaneOf(game);
            float along = Vector2.Dot(WheelHome, plane);
            Vector2 seaward = along >= 0f ? plane : -plane;
            Log("[wheel-wear] the stand is " + (game.ArenaHalfSize - Mathf.Abs(along)).ToString("F0") + " m from the edge on its sea side and "
                + (game.ArenaHalfSize + Mathf.Abs(along)).ToString("F0") + " m on the other");
            Check(Mathf.Abs(along) > 1f, "the stand is nearer one edge than the other");
            Check(!Ui.WheelGaugeShown, "no gauge before the ride");

            // 1. Facing the sea as it gets on, it still leaves toward the middle of the land, whole.
            yield return BoardWheel(seaward * WheelAimAlong);
            Check(Vector2.Dot(SimMe.Facing, seaward) > 0.7f, "the rider faced the sea side as it got on");
            Check(Vector2.Dot(sim.Wheel.Heading, -seaward) > 0.99f, "the wheel left toward the middle of the land");
            Check(Mathf.Abs(sim.Wheel.Durability + (sim.Wheel.Broken * game.WheelBuildingWear) - game.WheelDurability) < 0.01f && game.WheelDurability > 0f,
                "the ride began with the wheel whole: " + sim.Wheel.Durability.ToString("F0") + " after " + sim.Wheel.Broken + " buildings");
            yield return WaitSeconds(0.2f);
            Check(Ui.WheelGaugeShown && !Ui.TicketShown, "the gauge stands where the ticket was");
            yield return Screenshot("01-left-toward-the-city-with-the-gauge");

            // 2. Each building takes its wear off, the gauge follows, and the sixth breaks it.
            float worst = 0f;
            bool pictured = false;
            float limit = Time.time + 14f;
            while (broken == 0 && Time.time < limit)
            {
                int flattened = sim.Wheel.Broken;
                float left = sim.Wheel.Durability;
                yield return null;
                yield return null;
                if (broken == 0 && sim.Wheel.Broken == flattened && sim.Wheel.IsLoose)
                {
                    // Nothing changed for two frames, so the HUD has what the rules have.
                    worst = Mathf.Max(worst, WheelGaugeOff(sim, game));
                    Check(Mathf.Abs(left + (flattened * game.WheelBuildingWear) - game.WheelDurability) < 0.01f,
                        "each building takes its wear off the wheel: " + left.ToString("F0") + " after " + flattened);
                    if (!pictured && flattened >= 3)
                    {
                        pictured = true;
                        Log("[wheel-wear] after " + flattened + " buildings the wheel can take " + left.ToString("F0") + " and the gauge is at " + Ui.WheelGaugeFill.ToString("F2"));
                        yield return Screenshot("02-gauge-after-three-buildings");
                    }
                }
            }

            Log("[wheel-wear] it flattened " + sim.Wheel.Broken + " buildings and broke (why " + why + "); the gauge was at most " + worst.ToString("F3") + " off");
            Check(broken == 1 && why == WheelState.BrokenByBuildings && sim.Wheel.Broken == 6, "the sixth building broke the wheel: " + sim.Wheel.Broken);
            Check(pictured && worst < WheelGaugeSlack, "the gauge followed the rules: at most " + worst.ToString("F3") + " off");
            yield return WaitSeconds(0.3f);
            Check(!SimMe.RidingWheel && !Ui.WheelGaugeShown, "its rider fell off and the gauge is gone");

            // 3. A monster in its way: hurt, and the wheel rolls on with half left; the same one is hit again only
            // after the wait, and that breaks it. Buildings take nothing here, so the monsters alone wear it.
            yield return WaitUntil(() => sim.Wheel.Phase == WheelPhase.OnStand, game.WheelRespawnSeconds + 3f, "the wheel stands again");
            game.WheelBuildingWear = 0f;
            broken = 0;
            _wheelHits = 0;
            yield return BoardWheel(seaward * WheelAimAlong);
            float foeBefore = SimFoe.Health;
            SimFoe.Position = sim.Wheel.Position + (sim.Wheel.Heading * WheelFoeFarAhead);
            yield return WaitUntil(() => _wheelHits >= 1, 5f, "the wheel hits the opponent");
            yield return WaitSeconds(0.15f);
            Check(Mathf.Abs(foeBefore - SimFoe.Health - game.WheelMonsterDamage) < 0.01f, "the wheel hurt the opponent " + game.WheelMonsterDamage);
            Check(SimMe.RidingWheel && sim.Wheel.Phase == WheelPhase.Ridden && broken == 0, "one monster does not break it");
            Check(Mathf.Abs(sim.Wheel.Durability - (game.WheelDurability - game.WheelMonsterWear)) < 0.01f, "the monster took its wear off: " + sim.Wheel.Durability.ToString("F0") + " left");
            Check(WheelGaugeOff(sim, game) < WheelGaugeSlack, "the gauge shows it: " + Ui.WheelGaugeFill.ToString("F2"));
            yield return Screenshot("03-rolls-on-after-a-monster-gauge-half");

            // Kept in its way from here on: not hit again until the wait is over.
            limit = Time.time + game.WheelRehitSeconds + 3f;
            while (_wheelHits < 2 && sim.Wheel.IsLoose && Time.time < limit)
            {
                SimFoe.Position = sim.Wheel.Position + (sim.Wheel.Heading * WheelFoeCloseAhead);
                SimFoe.Knockback = Vector2.zero;
                SimFoe.Height = 0f;
                yield return null;
            }

            yield return WaitSeconds(0.2f);
            float between = _wheelSecondHitAt - _wheelFirstHitAt;
            Log("[wheel-wear] the same monster was hit again " + between.ToString("F2") + " s after the first (the wait is " + game.WheelRehitSeconds + " s)");
            Check(_wheelHits == 2 && between > game.WheelRehitSeconds - WheelRehitSlack && between < game.WheelRehitSeconds + WheelRehitSlack + 0.2f,
                "in its way all the while, the same monster was hit again only after the wait: " + between.ToString("F2") + " s");
            Check(Mathf.Abs(foeBefore - SimFoe.Health - (2f * game.WheelMonsterDamage)) < 0.01f, "two hits hurt it twice");
            Check(broken == 1 && why == WheelState.BrokenByAMonster && !SimMe.RidingWheel, "the second monster hit broke the wheel");

            // 4. A blow on the rider: it stays on, unpushed, loses the blow's health, and the wheel loses twice that.
            SimFoe.Position = new Vector2(-150f, -150f);
            yield return WaitUntil(() => sim.Wheel.Phase == WheelPhase.OnStand, game.WheelRespawnSeconds + 3f, "the wheel stands again");
            broken = 0;
            yield return BoardWheel(seaward * WheelAimAlong);
            yield return WaitSeconds(0.3f);
            float health = SimMe.Health;
            float whole = sim.Wheel.Durability;
            int mine = View.LocalSlot;
            sim.StrikeForTesting(mine, SimFoe.Slot, WheelRiderBlow);
            yield return WaitSeconds(0.25f);
            Check(SimMe.RidingWheel && sim.Wheel.Phase == WheelPhase.Ridden && sim.Wheel.Rider == mine, "a blow does not knock the rider off");
            Check(Mathf.Abs(health - SimMe.Health - WheelRiderBlow) < 0.01f, "the blow hurt the rider as ever: " + SimMe.Health.ToString("F0"));
            Check(SimMe.Action != MonsterAction.Stunned && SimMe.Knockback.sqrMagnitude < 0.0001f, "the rider is neither stunned nor pushed");
            Check(Mathf.Abs(whole - sim.Wheel.Durability - (WheelRiderBlow * game.WheelRiderHitWearFactor)) < 0.01f && game.WheelRiderHitWearFactor > 0f,
                "the wheel lost the blow times " + game.WheelRiderHitWearFactor + ": " + sim.Wheel.Durability.ToString("F0") + " left");
            Check(Ui.WheelGaugeShown && WheelGaugeOff(sim, game) < WheelGaugeSlack, "the gauge shows it: " + Ui.WheelGaugeFill.ToString("F2"));
            yield return Screenshot("04-rider-hit-stays-on-and-the-gauge-drops");

            // Blows until the wheel is worn out: it breaks, and the rider falls.
            int blows = 1;
            while (sim.Wheel.Phase == WheelPhase.Ridden && blows < 12)
            {
                sim.StrikeForTesting(mine, SimFoe.Slot, WheelRiderBlow);
                blows++;
                yield return WaitSeconds(0.1f);
            }

            yield return WaitSeconds(0.3f);
            Log("[wheel-wear] " + blows + " blows of " + WheelRiderBlow + " on the rider wore the wheel out (why " + why + "); the rider has " + SimMe.Health.ToString("F0") + " left");
            Check(broken == 1 && why == WheelState.BrokenByABlow && blows == Mathf.CeilToInt(game.WheelDurability / (WheelRiderBlow * game.WheelRiderHitWearFactor)),
                "blows on its rider wore the wheel out: " + blows);
            Check(!SimMe.RidingWheel && SimMe.Health > 0f && !Ui.WheelGaugeShown, "the rider fell off alive, and the gauge is gone");
            yield return Screenshot("05-broken-by-blows-on-its-rider");

            View.EventRaised -= WatchWheelHits;
            _lookTarget = null;
            game.WheelBuildingWear = buildingWear;
            game.WheelRespawnSeconds = wait;
        }
    }
}
#endif
