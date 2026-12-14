#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 078: the Ferris wheel. Alone: it stands in the park (modelled in Blender); with a ticket (story 089;
    /// the jump boost, then the finale, before) F beside it rides it off its stand; it rolls through the city flattening buildings until it breaks
    /// (pictured frame by frame), it hurts a monster in its way and breaks, it rolls on into the sea after its
    /// rider gets off, it breaks when its time runs out, and it stands on its stand again after its wait. In a
    /// LAN match the client rides it and sees it roll.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        Vector2 WheelHome => CityLayout.FerrisWheelCenter;

        /// <summary>Gives the monster a ticket, stands it beside the wheel's stand facing <paramref name="toward"/>, and presses F (story 089).</summary>
        IEnumerator BoardWheel(Vector2 toward)
        {
            GameConfig game = Flow.Config;
            SimMe.HasWheelTicket = true;
            SimMe.Position = WheelHome + new Vector2(game.WheelStandHalfWidth + game.MonsterRadius, 0f);
            AimAt(WheelHome + toward);
            yield return WaitSeconds(0.6f);
            yield return PulseKey(Key.F);
            yield return WaitUntil(() => SimMe.RidingWheel, 2f, "on the Ferris wheel");
        }

        /// <summary>Jumps, and jumps again in the air a moment later, holding the second until <paramref name="done"/> or a while.</summary>
        IEnumerator DoubleJump(System.Func<bool> done)
        {
            SetKey(Key.Space, true);
            yield return WaitSeconds(0.22f);
            SetKey(Key.Space, false);
            yield return null;
            yield return null;
            SetKey(Key.Space, true);
            yield return WaitUntil(done, 1.5f, "high enough after two jumps");
        }

        IEnumerator WheelScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            float wait = game.WheelRespawnSeconds;
            float wear = game.WheelBuildingWear;
            game.WheelRespawnSeconds = 3f;
            int broken = 0;
            int sunk = 0;
            float why = -1f;
            View.EventRaised += simEvent =>
            {
                if (simEvent.Kind == SimEventKind.WheelBroken)
                {
                    broken++;
                    why = simEvent.Value;
                }

                sunk += simEvent.Kind == SimEventKind.WheelSunk ? 1 : 0;
            };

            // The wheel on its stand, as modelled.
            Check(GameObject.Find("FerrisStand") != null && GameObject.Find("FerrisWheel") != null, "the stand and the wheel are the Blender models");
            SimMe.Position = WheelHome + new Vector2(-24f, -30f);
            AimAt(WheelHome);
            yield return WaitSeconds(1f);
            yield return Screenshot("01-wheel-on-its-stand");

            // On it, and through the city until six buildings break it.
            yield return BoardWheel(new Vector2(0f, -60f));
            Check(SimMe.RidingWheel && sim.Wheel.Phase == WheelPhase.Ridden && !SimMe.HasWheelTicket, "with a ticket F rides the wheel off its stand, and the ticket is used up");
            yield return WaitSeconds(0.2f);
            Check(View.Wheel.Shown == WheelPhase.Ridden, "the wheel is drawn off its stand");
            yield return Screenshot("02-on-the-wheel");
            for (int frame = 0; frame < 4 && broken == 0; frame++)
            {
                yield return WaitSeconds(0.3f);
                yield return Screenshot("03-rolling-" + frame);
            }

            yield return WaitUntil(() => broken >= 1 || sunk >= 1, 10f, "the wheel breaks");
            Log("[wheel] it flattened " + sim.Wheel.Broken + " buildings and broke (why " + why + ")");
            Check(broken == 1 && why == WheelState.BrokenByBuildings && sim.Wheel.Broken == Mathf.CeilToInt(game.WheelDurability / game.WheelBuildingWear),
                "six buildings broke the wheel: " + sim.Wheel.Broken);
            Check(!SimMe.RidingWheel, "its rider fell off");
            yield return WaitSeconds(0.2f);
            yield return Screenshot("04-wheel-broken");

            // Back on its stand after its wait.
            yield return WaitUntil(() => sim.Wheel.Phase == WheelPhase.OnStand, game.WheelRespawnSeconds + 3f, "the wheel stands again");
            yield return WaitSeconds(0.3f);
            Check(View.Wheel.Shown == WheelPhase.OnStand && (View.City.WheelTransform.position - View.City.WheelStandPosition).magnitude < 0.1f, "the wheel is back on its stand");
            SimMe.Position = WheelHome + new Vector2(-24f, -30f);
            AimAt(WheelHome);
            yield return WaitSeconds(0.8f);
            yield return Screenshot("05-back-on-its-stand");

            // A monster in its way: 35, and the wheel rolls on (story 122, pictured by wheel-wear); the second time
            // it hits one it breaks. Buildings wear it no more from here on, so that only what is tested ends a ride.
            game.WheelBuildingWear = 0f;
            yield return BoardWheel(new Vector2(0f, -60f));
            float foeBefore = SimFoe.Health;
            broken = 0;
            SimFoe.Position = sim.Wheel.Position + (sim.Wheel.Heading * 32f);
            yield return WaitUntil(() => SimFoe.Health < foeBefore, 5f, "the wheel hits the opponent");
            yield return Screenshot("06-wheel-hits-the-opponent");
            Log("[wheel] the opponent went from " + foeBefore.ToString("F0") + " to " + SimFoe.Health.ToString("F0"));
            Check(Mathf.Abs(foeBefore - SimFoe.Health - game.WheelMonsterDamage) < 0.01f && broken == 0 && SimMe.RidingWheel,
                "the wheel hurt the opponent " + game.WheelMonsterDamage + " and rolled on");
            yield return WaitSeconds(game.WheelRehitSeconds);
            SimFoe.Position = sim.Wheel.Position + (sim.Wheel.Heading * 32f);
            SimFoe.Knockback = Vector2.zero;
            SimFoe.Height = 0f;
            yield return WaitUntil(() => broken >= 1, 5f, "the wheel hits the opponent again");
            Check(broken == 1 && why == WheelState.BrokenByAMonster && Mathf.Abs(foeBefore - SimFoe.Health - (2f * game.WheelMonsterDamage)) < 0.01f,
                "the second monster it hit broke the wheel");

            // Off it early: it rolls on into the sea.
            yield return WaitUntil(() => sim.Wheel.Phase == WheelPhase.OnStand, game.WheelRespawnSeconds + 3f, "the wheel stands again");
            SimFoe.Position = new Vector2(-150f, -150f);
            yield return BoardWheel(new Vector2(0f, 60f));
            sim.Wheel.Heading = Vector2.right;
            yield return WaitSeconds(0.3f);
            yield return PulseKey(Key.Space);
            yield return WaitSeconds(0.2f);
            Check(!SimMe.RidingWheel && sim.Wheel.Phase == WheelPhase.Rolling, "a jump gets off, and the wheel rolls on alone");
            AimAt(sim.Wheel.Position + new Vector2(60f, 0f));
            for (int frame = 0; frame < 4 && sunk == 0; frame++)
            {
                yield return WaitSeconds(0.5f);
                yield return Screenshot("07-to-the-sea-" + frame);
            }

            yield return WaitUntil(() => sunk >= 1, 6f, "the wheel rolls into the sea");
            yield return Screenshot("08-in-the-sea");
            Check(sunk == 1, "the wheel rolled into the sea");

            // Off it with nothing in its way: its time runs out.
            yield return WaitUntil(() => sim.Wheel.Phase == WheelPhase.OnStand, game.WheelRespawnSeconds + 3f, "the wheel stands again");
            broken = 0;
            yield return BoardWheel(new Vector2(0f, -60f));
            sim.Wheel.Heading = Vector2.left;
            Vector2 heading = sim.Wheel.Heading;

            // Steered like a car (2026-12-01): forward and back do nothing, it never slows or backs up.
            Vector2 before = sim.Wheel.Position;
            SetKey(Key.S, true);
            yield return WaitSeconds(0.25f);
            SetKey(Key.S, false);
            Check(Vector2.Angle(heading, sim.Wheel.Heading) < 1f && Vector2.Dot(sim.Wheel.Position - before, heading) > 2f, "back neither turns nor stops it");

            // A turns it to its own left, whichever way the view looks.
            SetKey(Key.A, true);
            yield return WaitSeconds(0.4f);
            SetKey(Key.A, false);
            float turned = Vector2.Angle(heading, sim.Wheel.Heading);
            Log("[wheel] the left key turned it " + turned.ToString("F0") + " degrees in 0.4 s");
            Check(turned > 15f && sim.Wheel.Heading.y < 0f, "the left key turns the wheel to its left: " + turned.ToString("F0") + " degrees");
            yield return PulseKey(Key.Space);
            float left = Time.realtimeSinceStartup;
            yield return WaitUntil(() => broken >= 1, game.WheelRollSeconds + 2f, "the wheel's time runs out");
            Check(broken == 1 && why == WheelState.BrokenByTime, "after " + (Time.realtimeSinceStartup - left).ToString("F1") + " s alone it broke by time");
            _lookTarget = null;
            game.WheelBuildingWear = wear;
            game.WheelRespawnSeconds = wait;
        }

        IEnumerator WheelNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return WheelNetHost();
            }
            else
            {
                yield return WheelNetClient();
            }
        }

        IEnumerator WheelNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            int broken = 0;
            View.EventRaised += simEvent => broken += simEvent.Kind == SimEventKind.WheelBroken || simEvent.Kind == SimEventKind.WheelSunk ? 1 : 0;
            yield return WaitSeconds(1f);
            them.HasWheelTicket = true;
            them.Position = WheelHome + new Vector2(game.WheelStandHalfWidth + game.MonsterRadius + 0.5f, 0f);
            SimMe.Position = WheelHome + new Vector2(-40f, -60f);
            yield return WaitUntil(() => them.RidingWheel, 20f, "the client rides the wheel");
            Check(them.RidingWheel && sim.Wheel.Rider == them.Slot && !them.HasWheelTicket, "the client's F rode the wheel off its stand with its ticket");
            yield return WaitUntil(() => broken >= 1, 15f, "the client's wheel breaks");
            Log("[wheel] host: the client's wheel flattened " + sim.Wheel.Broken + " buildings");
            Check(broken >= 1 && sim.Wheel.Broken > 0, "the host's rules flattened the buildings in the client's way");
            yield return Screenshot("11-host-after-the-client-rode");
            yield return WaitSeconds(3f);
        }

        IEnumerator WheelNetClient()
        {
            int mine = View.LocalSlot;
            yield return WaitUntil(() => View.Latest.Monster(mine).HasTicket
                && (View.Latest.Monster(mine).Position - WheelHome).magnitude < 12f, 20f, "beside the wheel with a ticket");
            AimAt(WheelHome + new Vector2(0f, -60f));
            yield return WaitSeconds(0.8f);
            Check(Ui.BoardOffered, "beside the wheel with a ticket the HUD offers to get on");
            yield return PulseKey(Key.F);
            yield return WaitUntil(() => View.Latest.WheelRider == mine, 3f, "the client is on the wheel");
            yield return WaitSeconds(0.3f);
            Check(View.Wheel.Shown == WheelPhase.Ridden, "the client draws the wheel off its stand");
            yield return Screenshot("09-client-on-the-wheel");

            // Story 122: the client's HUD shows what its wheel can still take, from the host's state.
            Check(Ui.WheelGaugeShown && !Ui.TicketShown, "the client's gauge stands where its ticket was");
            yield return WaitSeconds(0.6f);
            float away = (View.City.WheelTransform.position - View.City.WheelStandPosition).magnitude;
            Check(away > 8f, "the client sees it roll away from its stand: " + away.ToString("F0") + " m");
            yield return Screenshot("10-client-rolling");
            yield return WaitUntil(() => View.Latest.WheelDurabilityShare < 1f || View.Latest.Wheel == WheelPhase.Gone, 10f, "the client's wheel flattens a building");
            float share = View.Latest.WheelDurabilityShare;
            float off = 1f;
            for (int frame = 0; frame < 30 && off >= WheelGaugeSlack; frame++)
            {
                // The HUD draws a state a frame after it arrives.
                yield return null;
                share = View.Latest.WheelDurabilityShare;
                off = Mathf.Abs(Ui.WheelGaugeFill - share);
            }

            Log("[wheel] client: the state says the wheel can still take " + share.ToString("F2") + " of itself, and the gauge is at " + Ui.WheelGaugeFill.ToString("F2"));
            Check(View.Latest.Wheel == WheelPhase.Ridden && share > 0f && share < 1f && off < WheelGaugeSlack,
                "the client's gauge shows the wear the host's state carries: " + Ui.WheelGaugeFill.ToString("F2") + " for " + share.ToString("F2"));
            yield return Screenshot("10b-client-gauge-after-a-building");
            yield return WaitUntil(() => View.Latest.Wheel == WheelPhase.Gone, 15f, "the wheel is gone");
            _lookTarget = null;
        }
    }
}
#endif
