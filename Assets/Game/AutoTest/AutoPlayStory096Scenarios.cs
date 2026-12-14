#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 096, pulling up only what the crosshair is on, only while the button is held, and not what someone else
    /// is pulling. <c>crosshair-grab</c>: beside a large building, the crosshair along its wall leaves it outlined as
    /// within reach but not offered, and a press pulls nothing up; on its wall it is the target; let go halfway the
    /// pull stops; held through it comes up; one the opponent is pulling is not outlined and a press does nothing.
    /// <c>crosshair-net-host</c> and <c>crosshair-net-client</c>: the host pulls a building up slowly while the client
    /// stands at its other side; the client's screen does not offer it and the client's press takes nothing; once the
    /// host lets go the client lets go halfway (stopped), then holds through and takes it.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How long the host keeps its slow pull going in the two-device scenario, in seconds.</summary>
        const float HostPullSeconds = 7f;

        int _grabCancels;

        void CountGrabCancels(SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.GrabCancelled && simEvent.Monster == View.LocalSlot)
            {
                _grabCancels++;
            }
        }

        /// <summary>
        /// The building of a size nearest a point that has two clear sides to stand at (opposite or not), or -1.
        /// The same on every machine: it reads only the layout and what stands.
        /// </summary>
        int TwoSidedBuilding(BuildingSize size, Vector2 near, out Vector2 first, out Vector2 second)
        {
            GameConfig game = Flow.Config;
            BuildingPlacement[] layout = View.Layout;
            var order = new List<int>();
            for (int i = 0; i < layout.Length; i++)
            {
                if (layout[i].Size == size && View.IsStanding(i))
                {
                    order.Add(i);
                }
            }

            order.Sort((a, b) => (layout[a].Position - near).sqrMagnitude.CompareTo((layout[b].Position - near).sqrMagnitude));
            var clear = new List<Vector2>(4);
            foreach (int building in order)
            {
                clear.Clear();
                float half = game.SpecOf(size).FootprintHalfSize;
                foreach (Vector2 side in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                {
                    Vector2 spot = layout[building].Position + (side * (half + game.MonsterRadius + 1f));
                    bool open = Mathf.Abs(spot.x) < game.ArenaHalfSize - 10f && Mathf.Abs(spot.y) < game.ArenaHalfSize - 10f;
                    for (int i = 0; i < layout.Length && open; i++)
                    {
                        open = i == building || !View.IsStanding(i)
                            || CollisionMath.DistanceToSquare(spot, layout[i].Position, game.SpecOf(layout[i].Size).FootprintHalfSize) > game.MonsterRadius + 0.5f;
                    }

                    if (open)
                    {
                        clear.Add(spot);
                    }
                }

                if (clear.Count >= 2)
                {
                    first = clear[0];
                    second = clear[1];
                    return building;
                }
            }

            first = Vector2.zero;
            second = Vector2.zero;
            return -1;
        }

        /// <summary>Turns the crosshair onto a building's wall, halfway up.</summary>
        void AimAtWall(int building)
        {
            _lookHeight = SpecAt(building).Height * 0.5f;
            AimAt(Layout[building].Position);
        }

        IEnumerator CrosshairGrabScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            View.EventRaised += CountGrabCancels;
            int building = TwoSidedBuilding(BuildingSize.Large, SimMe.Position, out Vector2 mine, out Vector2 theirs);
            if (building < 0)
            {
                Fail("no large building with two clear sides");
                yield break;
            }

            float pull = game.SpecOf(BuildingSize.Large).GrabSeconds;
            BuildingView view = View.BuildingAt(building);
            SimFoe.Position = mine + ((mine - Layout[building].Position).normalized * 60f);
            SimMe.Position = mine;
            yield return WaitSeconds(0.5f);
            SimMe.Position = mine;

            // The crosshair along the wall, past the building: it is within reach and outlined, but not the target.
            Vector2 outward = (mine - Layout[building].Position).normalized;
            var along = new Vector2(-outward.y, outward.x);
            _lookHeight = 0f;
            AimAt(mine + (along * 30f));
            yield return WaitSeconds(0.8f);
            Check(view.Mark == BuildingMark.InReach && Ui.OfferedBuilding != building,
                "with the crosshair beside it, the building in reach is outlined but not offered: " + view.Mark + ", offered " + Ui.Offered + " " + Ui.OfferedBuilding);
            yield return Screenshot("01-crosshair-beside");
            int cancels = _grabCancels;
            yield return PulseLeftMouse();
            yield return WaitSeconds(pull + 0.3f);
            Check(SimMe.GrabTarget != building && SimMe.HeldBuilding != building && View.IsStanding(building), "a press beside it does not pull it up");
            if (SimMe.HeldBuilding != MonsterState.NoBuilding)
            {
                // The crosshair along the street came to rest on another building in reach, which came up instead.
                Log("the press beside it took building " + SimMe.HeldBuilding + ", the crosshair's; dropping it");
                yield return PressDrop();
                yield return WaitSeconds(0.5f);
                SimMe.Position = mine;
            }

            // On its wall it is the one a press would take.
            AimAtWall(building);
            yield return WaitSeconds(0.8f);
            Check(Ui.Offered == GameUI.OfferedAction.Grab && Ui.OfferedBuilding == building && view.Mark == BuildingMark.Target,
                "with the crosshair on its wall the building is the target: " + Ui.Offered + " " + Ui.OfferedBuilding + ", " + view.Mark);
            yield return Screenshot("02-crosshair-on-it");

            // Pressed, then let go halfway: the pull stops and the building stays.
            cancels = _grabCancels;
            SetActionButton(true);
            yield return WaitUntil(() => SimMe.GrabTarget == building, 1f, "the pull begins");
            yield return WaitSeconds(pull * 0.35f);
            Check(SimMe.GrabTarget == building, "still pulling while the button is down");
            SetActionButton(false);
            yield return WaitSeconds(pull + 0.3f);
            Check(SimMe.GrabTarget == MonsterState.NoBuilding && SimMe.HeldBuilding == MonsterState.NoBuilding && View.IsStanding(building) && _grabCancels > cancels,
                "let go halfway, the pull stops and the building stays: cancels " + (_grabCancels - cancels));

            // The opponent begins to pull it up from its other side: it is not outlined, and a press takes nothing.
            MonsterState foe = SimFoe;
            foe.Position = theirs;
            yield return WaitSeconds(0.3f);
            foe.Position = theirs;
            foe.Action = MonsterAction.Grabbing;
            foe.GrabTarget = building;
            foe.GrabDuration = 30f;
            foe.ActionTimer = 30f;
            yield return WaitSeconds(0.6f);
            Check(foe.GrabTarget == building, "the opponent is pulling the building up");
            Check(view.Mark == BuildingMark.None && Ui.OfferedBuilding != building,
                "a building the opponent is pulling is not outlined nor offered: " + view.Mark + ", offered " + Ui.Offered + " " + Ui.OfferedBuilding);
            yield return Screenshot("03-opponent-pulling-it");
            SetActionButton(true);
            float until = Time.realtimeSinceStartup + 1f;
            bool took = false;
            while (Time.realtimeSinceStartup < until)
            {
                took |= SimMe.GrabTarget == building || SimMe.HeldBuilding == building;
                yield return null;
            }

            SetActionButton(false);
            Check(!took, "a press on a building the opponent is pulling takes nothing");

            // The opponent lets go; held through, the pull brings it up.
            foe.Action = MonsterAction.Free;
            foe.GrabTarget = MonsterState.NoBuilding;
            foe.ActionTimer = 0f;
            foe.Position = mine + ((mine - Layout[building].Position).normalized * 60f);
            yield return WaitSeconds(0.6f);
            AimAtWall(building);
            yield return WaitSeconds(0.6f);
            SetActionButton(true);
            yield return WaitUntil(() => SimMe.HeldBuilding == building, pull + 2f, "held through, the building comes up");
            SetActionButton(false);
            Check(SimMe.HeldBuilding == building, "held through the pull, the building is in hand");
            yield return WaitSeconds(0.8f);
            yield return Screenshot("04-held-through");
            View.EventRaised -= CountGrabCancels;
        }

        IEnumerator CrosshairNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Flow.Config.GroundItemMax = 0;
            yield return WaitSeconds(1f);
            int building = TwoSidedBuilding(BuildingSize.Large, RoadPoint(0f), out Vector2 hostSide, out Vector2 clientSide);
            if (building < 0)
            {
                Fail("no large building with two clear sides");
                yield break;
            }

            if (isHost)
            {
                yield return CrosshairNetHost(building, hostSide, clientSide);
            }
            else
            {
                yield return CrosshairNetClient(building);
            }
        }

        IEnumerator CrosshairNetHost(int building, Vector2 hostSide, Vector2 clientSide)
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            for (int i = 0; i < 20; i++)
            {
                SimMe.Position = hostSide;
                them.Position = clientSide;
                yield return null;
            }

            // The host pulls it up slowly; the client tries to take it meanwhile.
            yield return WaitSeconds(2f);
            AimAtWall(building);
            yield return WaitSeconds(0.8f);
            SetActionButton(true);
            yield return WaitUntil(() => SimMe.GrabTarget == building, 2f, "the host begins to pull the building up");
            float until = Time.realtimeSinceStartup + HostPullSeconds;
            bool clientTook = false;
            while (Time.realtimeSinceStartup < until && SimMe.GrabTarget == building)
            {
                SimMe.ActionTimer = SimMe.GrabDuration;
                clientTook |= them.GrabTarget == building || them.HeldBuilding == building;
                yield return null;
            }

            Check(SimMe.GrabTarget == building, "the host kept pulling for " + HostPullSeconds + " s");
            Check(!clientTook, "meanwhile the client could not take the building the host was pulling");
            SetActionButton(false);
            yield return WaitSeconds(0.3f);
            Check(SimMe.GrabTarget == MonsterState.NoBuilding && sim.Buildings[building].Phase == BuildingPhase.Standing, "the host let go: the pull stopped and the building stands");

            // Now the client lets go halfway once, then holds through and takes it.
            yield return WaitUntil(() => them.HeldBuilding == building, 25f, "the client holds the building");
            Check(them.HeldBuilding == building, "held through, the client's monster took the building");
            yield return WaitSeconds(2f);
        }

        IEnumerator CrosshairNetClient(int building)
        {
            int mine = View.LocalSlot;
            int host = 1 - mine;
            float pull = Flow.Config.SpecOf(BuildingSize.Large).GrabSeconds;
            yield return WaitUntil(() => View.Latest.Monster(host).Grabbing == building, 25f, "the host pulls the building up");
            AimAtWall(building);
            yield return WaitSeconds(0.8f);
            BuildingView view = View.BuildingAt(building);
            Check(Ui.OfferedBuilding != building && view.Mark == BuildingMark.None,
                "the client's screen does not offer or outline the building the host is pulling: " + Ui.Offered + " " + Ui.OfferedBuilding + ", " + view.Mark);
            yield return Screenshot("05-client-host-pulling");
            SetActionButton(true);
            yield return WaitSeconds(1f);
            SetActionButton(false);
            Check(View.Latest.Monster(mine).Grabbing != building && View.Latest.Monster(mine).Held != building, "the client's press took nothing");

            // The host lets go; the client presses and lets go halfway, then holds through.
            yield return WaitUntil(() => View.Latest.Monster(host).Grabbing == MonsterState.NoBuilding, 15f, "the host lets go");
            yield return WaitSeconds(0.8f);
            AimAtWall(building);
            yield return WaitSeconds(0.6f);
            SetActionButton(true);
            yield return WaitUntil(() => View.Latest.Monster(mine).Grabbing == building, 2f, "the client's pull begins");
            yield return WaitSeconds(pull * 0.3f);
            SetActionButton(false);
            yield return WaitSeconds(pull + 0.6f);
            Check(View.Latest.Monster(mine).Held != building && View.Latest.Monster(mine).Grabbing == MonsterState.NoBuilding && View.IsStanding(building),
                "the client let go halfway: its pull stopped and the building stands");
            SetActionButton(true);
            yield return WaitUntil(() => View.Latest.Monster(mine).Held == building, pull + 3f, "the client holds the building");
            SetActionButton(false);
            Check(View.Latest.Monster(mine).Held == building, "held through, the client's monster has the building");
            yield return WaitSeconds(1f);
            yield return Screenshot("06-client-held-through");
            yield return WaitSeconds(3f);
        }
    }
}
#endif
