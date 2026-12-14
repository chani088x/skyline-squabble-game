#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 087: the Ferris wheel ticket; story 089: F gets on with it. Alone: beside the wheel without a ticket F
    /// does nothing; a ticket on the ground is drawn as its Blender model with a pink ring; walking over it takes it,
    /// the HUD shows it and the wheel lights up for its holder; with it a double jump beside the wheel no longer gets
    /// on, F does, and the ride uses it up. In a LAN match the client picks one up, sees it on its HUD and rides with
    /// it by F.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        IEnumerator TicketScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            var items = Object.FindAnyObjectByType<GroundItemsView>();
            Check(items != null && items.TicketPrefab != null, "the ground items have a ticket model");
            Check(!Ui.TicketShown && !View.Wheel.Glowing, "no ticket and a dark wheel at the start");

            // Beside the wheel with no ticket: nothing is offered and F does nothing (story 089).
            SimMe.Position = WheelHome + new Vector2(game.WheelStandHalfWidth + game.MonsterRadius, 0f);
            AimAt(WheelHome + new Vector2(0f, -60f));
            yield return WaitSeconds(0.6f);
            Check(!Ui.BoardOffered, "without a ticket getting on is not offered");
            yield return PulseKey(Key.F);
            yield return WaitSeconds(0.3f);
            Check(!SimMe.RidingWheel && sim.Wheel.Phase == WheelPhase.OnStand, "without a ticket F does not get on");

            // A ticket on the road ahead, drawn as the ticket.
            yield return StandInTheOpen();
            // On a road: on the on-screen controller the monster need not face straight down the road, and a spot
            // ahead of it can fall in a building, which pushes it back out before it reaches the ticket.
            Vector2 spot = CityRouter.NearestRoadPoint(SimMe.Position + (SimMe.Facing * 14f));
            GroundItem ticket = sim.SpawnGroundItem(GroundItemKind.WheelTicket, spot);
            AimAt(spot);
            yield return WaitSeconds(1.2f);
            GameObject body = GameObject.Find("GroundItem_" + ticket.Id);
            Check(body != null && body.GetComponent<MeshFilter>().sharedMesh == items.TicketPrefab.GetComponent<MeshFilter>().sharedMesh,
                "the ticket on the ground is the ticket model");
            yield return Screenshot("01-ticket-on-the-ground");

            // Walked over: kept, on the HUD, and the wheel lights up for its holder.
            SimMe.Position = spot;
            yield return WaitSeconds(0.5f);

            // The wheel is lit in the frame after the ticket is shown: waited for, not caught between the two.
            yield return WaitUntil(() => View.Wheel.Glowing, 2f, "the wheel lit for the ticket");
            Check(SimMe.HasWheelTicket && SimMe.Pouch == MonsterState.NoItem && SimMe.HandIsFree, "the ticket is taken, apart from the pouch and the hand");
            Check(Ui.TicketShown, "the HUD shows the ticket");
            Check(View.Wheel.Glowing, "the wheel lights up for the holder");
            yield return Screenshot("02-ticket-on-the-hud");

            // Beside the wheel with it: a double jump no longer gets on (story 089) ...
            SimMe.Position = WheelHome + new Vector2(game.WheelStandHalfWidth + game.MonsterRadius, 0f);
            AimAt(WheelHome + new Vector2(0f, -60f));
            yield return WaitSeconds(0.6f);
            Check(Ui.BoardOffered, "with a ticket beside the wheel getting on is offered");
            yield return DoubleJump(() => SimMe.Height > 8f);
            SetKey(Key.Space, false);
            yield return WaitUntil(() => !SimMe.IsAirborne, 3f, "back on the ground");
            Check(!SimMe.RidingWheel && SimMe.HasWheelTicket, "a double jump beside it does not get on, and the ticket is kept");

            // ... F does, and the ride uses the ticket up. On the on-screen controller the action button reads
            // "ride" there and gets on instead (story 089).
            if (Ui.TouchActive)
            {
                Check(UiTextUnder("Touch_Action", Strings.TouchBoard), "on the controller the action button offers to ride");
                yield return Screenshot("03a-touch-ride-button");
                yield return ClickButton("Touch_Action");
            }
            else
            {
                yield return PulseKey(Key.F);
            }

            yield return WaitUntil(() => SimMe.RidingWheel, 2f, "on the Ferris wheel with the ticket");
            Check(SimMe.RidingWheel && sim.Wheel.Phase == WheelPhase.Ridden, "with the ticket F rides the wheel");
            Check(!SimMe.HasWheelTicket, "the ride used the ticket up");
            yield return WaitSeconds(0.4f);
            Check(!Ui.TicketShown, "the HUD no longer shows it");
            yield return Screenshot("03-riding-with-the-ticket");
            yield return PulseKey(Key.Space);
            _lookTarget = null;
        }

        IEnumerator TicketNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return TicketNetHost();
            }
            else
            {
                yield return TicketNetClient();
            }
        }

        IEnumerator TicketNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            yield return WaitSeconds(1f);

            // A ticket under the client's monster; then the client stood beside the wheel.
            sim.SpawnGroundItem(GroundItemKind.WheelTicket, them.Position);
            yield return WaitUntil(() => them.HasWheelTicket, 5f, "the client's monster takes the ticket");
            yield return WaitSeconds(2f);
            them.Position = WheelHome + new Vector2(game.WheelStandHalfWidth + game.MonsterRadius + 0.5f, 0f);
            SimMe.Position = WheelHome + new Vector2(-40f, -60f);
            yield return WaitUntil(() => them.RidingWheel, 20f, "the client rides the wheel with its ticket");
            Check(them.RidingWheel && !them.HasWheelTicket, "by the host's rules the client rode by F and used the ticket up");
            yield return WaitSeconds(3f);
        }

        IEnumerator TicketNetClient()
        {
            int mine = View.LocalSlot;
            yield return WaitUntil(() => View.Latest.Monster(mine).HasTicket, 20f, "the client holds a ticket");
            yield return WaitSeconds(0.3f);
            Check(Ui.TicketShown && View.Wheel.Glowing, "the client sees its ticket on the HUD and the wheel lit");
            yield return Screenshot("04-client-holds-a-ticket");
            yield return WaitUntil(() => (View.Latest.Monster(mine).Position - WheelHome).magnitude < 12f, 20f, "beside the wheel");
            AimAt(WheelHome + new Vector2(0f, -60f));
            yield return WaitSeconds(0.8f);
            Check(Ui.BoardOffered, "the client is offered to get on");
            yield return PulseKey(Key.F);
            yield return WaitUntil(() => View.Latest.WheelRider == mine, 3f, "the client is on the wheel");
            yield return WaitSeconds(0.4f);
            Check(!View.Latest.Monster(mine).HasTicket && !Ui.TicketShown, "the client rode by F, its ticket used up");
            yield return Screenshot("05-client-rides-with-the-ticket");
            _lookTarget = null;
        }
    }
}
#endif
