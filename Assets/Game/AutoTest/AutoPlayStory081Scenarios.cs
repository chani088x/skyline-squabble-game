#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 081: the downtown towers are huge buildings. Alone: a tower is a building of its own; a calm
    /// monster's grab only makes it shudder; raging (story 089; the power boost, then the finale, before) it comes
    /// up, is carried with the view backed off, is thrown and hurts; the rolling Ferris wheel flattens one. The
    /// computer opponent goes for a tower while it rages. In a LAN match the client, raging, pulls a tower up and
    /// throws it.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>A point beside a building, on a side clear of the others, where the grab reaches it.</summary>
        Vector2 BesideBuilding(int building)
        {
            GameConfig game = Flow.Config;
            BuildingPlacement[] layout = View.Layout;
            Vector2 at = layout[building].Position;
            float half = game.SpecOf(layout[building].Size).FootprintHalfSize;
            Vector2 best = at + new Vector2(half + game.MonsterRadius + 1f, 0f);
            foreach (Vector2 side in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
            {
                Vector2 spot = at + (side * (half + game.MonsterRadius + 1f));
                bool clear = true;
                for (int i = 0; i < layout.Length && clear; i++)
                {
                    clear = i == building || !View.IsStanding(i)
                        || CollisionMath.DistanceToSquare(spot, layout[i].Position, game.SpecOf(layout[i].Size).FootprintHalfSize) > game.MonsterRadius + 0.5f;
                }

                if (clear)
                {
                    return spot;
                }
            }

            return best;
        }

        /// <summary>Walks up to a building and pulls it up; false when it did not come up.</summary>
        IEnumerator PullBuilding(int building, System.Action<bool> done)
        {
            SimMe.Position = BesideBuilding(building);
            AimAt(View.Layout[building].Position);
            yield return WaitSeconds(0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.HeldBuilding == building, 5f, "pulled building " + building + " up");
            done(SimMe.HeldBuilding == building);
        }

        /// <summary>
        /// Throws the building in hand from the road down it, at the opponent: the view turns down the road,
        /// and the opponent is put where its crosshair sends the throw (a turn may stop short of the point).
        /// </summary>
        IEnumerator ThrowDownTheRoad(float foeAlong)
        {
            GameSimulation sim = Flow.Session.Simulation;
            SimMe.Position = RoadPoint(0f);
            Vector2 target = RoadPoint(foeAlong);
            SimFoe.Position = RoadPoint(foeAlong + 60f);
            AimAt(target);
            yield return WaitSeconds(0.9f);
            float range = SimMe.HeldBuilding >= 0 ? Flow.Config.SpecOf(View.Layout[SimMe.HeldBuilding].Size).MaxRange : foeAlong;
            Vector2 landing = sim.ClampAim(SimMe.Position, Flow.LocalInput.LastAim, range);
            _lookTarget = null;
            SimFoe.Position = landing;
            SimFoe.Knockback = Vector2.zero;
            yield return WaitSeconds(0.1f);
            SimFoe.Position = landing;
            yield return PulseLeftMouse();
        }

        /// <summary>How many buildings are towers (story 081): they come after every other building in the layout.</summary>
        int TowerCount()
        {
            int towers = 0;
            foreach (BuildingPlacement placement in View.Layout)
            {
                towers += placement.Size == BuildingSize.Huge ? 1 : 0;
            }

            return towers;
        }

        /// <summary>The tower nearest a point, as a building index.</summary>
        int NearestTower(Vector2 point)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < View.Layout.Length; i++)
            {
                float distance = (View.Layout[i].Position - point).sqrMagnitude;
                if (View.Layout[i].Size == BuildingSize.Huge && View.IsStanding(i) && distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        IEnumerator TowersScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            int mine = View.LocalSlot;
            int refused = 0;
            int towerBroken = -1;
            View.EventRaised += simEvent =>
            {
                refused += simEvent.Kind == SimEventKind.GrabRefused && simEvent.Monster == mine ? 1 : 0;
                if (simEvent.Kind == SimEventKind.BuildingBroken && simEvent.Size == (byte)BuildingSize.Huge)
                {
                    towerBroken = simEvent.Building;
                }
            };

            // The towers are buildings drawn as they always were.
            int towers = 0;
            for (int i = 0; i < View.Layout.Length; i++)
            {
                towers += View.Layout[i].Size == BuildingSize.Huge && View.BuildingAt(i) != null && View.BuildingAt(i).Size == BuildingSize.Huge ? 1 : 0;
            }

            Check(towers == 8, "every downtown tower is a building: " + towers);
            int tower = NearestTower(RoadPoint(0f));
            Vector2 foot = View.Layout[tower].Position;
            SimMe.Position = BesideBuilding(tower) + ((BesideBuilding(tower) - foot).normalized * 30f);
            AimAt(foot);
            yield return WaitSeconds(1f);
            yield return Screenshot("01-tower");

            // Calm, it only shudders.
            SimMe.Position = BesideBuilding(tower);
            AimAt(foot);
            yield return WaitSeconds(0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => refused > 0, 2f, "the tower refuses the grab");
            Check(refused > 0 && View.BuildingAt(tower).IsShuddering && SimMe.GrabTarget == MonsterState.NoBuilding, "a calm monster only makes the tower shudder");
            Check(sim.Buildings[tower].Phase == BuildingPhase.Standing, "the tower still stands");

            // Raging (story 089) it comes up, slowly, while the button is held (story 084).
            SimMe.Health = game.RageHealth;
            yield return WaitUntil(() => SimMe.IsRaging, 1f, "raging");
            yield return WaitSeconds(0.4f);
            float started = Time.realtimeSinceStartup;
            SetActionButton(true);
            yield return WaitUntil(() => SimMe.Action == MonsterAction.Grabbing, 1f, "pulling the tower");
            yield return WaitSeconds(0.7f);
            yield return Screenshot("02-pulling-the-tower");
            yield return WaitUntil(() => SimMe.HeldBuilding == tower, 5f, "the tower in hand");
            SetActionButton(false);
            float took = Time.realtimeSinceStartup - started;
            Log("[towers] the pull took " + took.ToString("F2") + " s");
            Check(SimMe.HeldBuilding == tower && took >= game.HugeSpec.GrabSeconds / game.RageGrabSpeedFactor * 0.9f, "raging, the tower comes up after its grab seconds (sped up by rage): " + took.ToString("F2"));

            // Carried with the view backed off, then thrown down the road at the opponent.
            SimMe.Position = RoadPoint(0f);
            AimAt(RoadPoint(26f));
            yield return WaitSeconds(1.4f);
            float distance = View.CameraRig.CurrentFollowDistance;
            Log("[towers] the view stands " + distance.ToString("F1") + " m back with the tower in hand");
            Check(distance > View.CameraRig.CarryFollowDistance, "the view backs off further than for a plain building: " + distance.ToString("F1"));
            yield return Screenshot("03-tower-in-hand");
            float health = SimFoe.Health;
            yield return ThrowDownTheRoad(26f);
            yield return WaitUntil(() => View.ActiveThrowCount > 0, 2f, "the tower flies");
            yield return WaitSeconds(0.5f);
            yield return Screenshot("04-tower-flying");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "the tower lands");
            yield return WaitSeconds(0.3f);
            Log("[towers] the opponent went from " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0"));
            Check(SimFoe.Health < health - 30f, "the thrown tower hurts the opponent: " + SimFoe.Health.ToString("F0"));
            Check(sim.Buildings[tower].Phase == BuildingPhase.Regrowing, "the thrown tower waits to stand again");
            yield return Screenshot("05-tower-landed");
            SimFoe.Health = game.MaxHealth;
            SimMe.Health = game.MaxHealth;

            // The rolling Ferris wheel flattens a tower.
            int target = NearestTower(Vector2.zero);
            yield return BoardWheel(new Vector2(0f, -60f));
            Vector2 at = View.Layout[target].Position;
            Vector2 heading = (at - WheelHome).normalized;
            sim.Wheel.Heading = heading;
            sim.Wheel.Position = at - (heading * (game.WheelRadius * game.WheelReachFactor + game.HugeSpec.FootprintHalfSize + 2f));
            SimMe.Position = sim.Wheel.Position;
            yield return WaitUntil(() => towerBroken == target, 3f, "the wheel flattens the tower");
            Check(towerBroken == target && sim.Buildings[target].Phase == BuildingPhase.Regrowing, "the rolling wheel flattens a tower");
            yield return WaitSeconds(0.2f);
            yield return Screenshot("06-wheel-flattens-tower");
            if (SimMe.RidingWheel)
            {
                yield return PulseKey(Key.Space);
            }

            yield return WaitSeconds(1f);
        }

        IEnumerator TowersAiScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            int theirs = 1 - View.LocalSlot;
            int pulled = -1;
            View.EventRaised += simEvent =>
            {
                if (simEvent.Kind == SimEventKind.GrabStarted && simEvent.Monster == theirs && pulled < 0)
                {
                    pulled = simEvent.Building;
                }
            };

            // The player far off and kept whole; the opponent a short way from a tower, raging (story 089).
            int tower = NearestTower(Vector2.zero);
            SimFoe.Position = BesideBuilding(tower) + ((BesideBuilding(tower) - View.Layout[tower].Position).normalized * 10f);
            float until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && (pulled < 0 || View.Layout[pulled].Size != BuildingSize.Huge))
            {
                SimMe.Position = RoadPoint(-160f);
                SimMe.Health = game.MaxHealth;
                SimFoe.Health = game.RageHealth;
                if (pulled >= 0 && View.Layout[pulled].Size != BuildingSize.Huge)
                {
                    pulled = -1;
                }

                yield return null;
            }

            Log("[towers] the computer opponent started pulling building " + pulled);
            Check(pulled >= 0 && View.Layout[pulled].Size == BuildingSize.Huge, "raging, the computer opponent went for a tower");
            yield return WaitSeconds(1.2f);
            yield return Screenshot("07-ai-tower");
        }

        IEnumerator TowersNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return TowersNetHost();
            }
            else
            {
                yield return TowersNetClient();
            }
        }

        IEnumerator TowersNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];

            // The client's monster raging beside a tower (story 089); the client pulls it up and throws it.
            int tower = NearestTower(RoadPoint(0f));
            yield return WaitSeconds(1f);
            them.Health = game.RageHealth;
            them.Position = BesideBuilding(tower);
            SimMe.Position = RoadPoint(-120f);
            float until = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < until && them.HeldBuilding != tower)
            {
                them.Health = Mathf.Min(them.Health, game.RageHealth);
                yield return null;
            }

            Check(them.HeldBuilding == tower, "the raging client pulled the tower up");
            yield return WaitUntil(() => sim.Buildings[tower].Phase == BuildingPhase.Regrowing, 20f, "the client throws the tower");
            Check(sim.Buildings[tower].Phase == BuildingPhase.Regrowing, "the client's tower landed");
            yield return WaitSeconds(2f);
        }

        IEnumerator TowersNetClient()
        {
            int mine = View.LocalSlot;
            yield return WaitSeconds(1f);
            int towers = 0;
            for (int i = 0; i < View.Layout.Length; i++)
            {
                towers += View.Layout[i].Size == BuildingSize.Huge && View.BuildingAt(i) != null ? 1 : 0;
            }

            Check(towers == 8, "the client draws every tower as a building: " + towers);
            int tower = NearestTower(RoadPoint(0f));
            float reach = Flow.Config.HugeSpec.FootprintHalfSize + Flow.Config.MonsterRadius + 3f;
            yield return WaitUntil(() => (View.Latest.Monster(mine).Position - View.Layout[tower].Position).magnitude < reach, 20f, "beside the tower");
            yield return WaitUntil(() => View.Latest.Monster(mine).Raging, 5f, "the client's monster raging");
            Check(View.Latest.Monster(mine).Raging, "the client's state says its monster rages");
            yield return WaitSeconds(0.6f);
            AimAt(View.Layout[tower].Position);
            yield return WaitSeconds(0.7f);
            SetActionButton(true);
            yield return WaitUntil(() => View.Latest.Monster(mine).Held == tower, 8f, "the client holds the tower");
            SetActionButton(false);
            Check(View.Latest.Monster(mine).Held == tower, "the client's monster holds the tower");
            yield return WaitSeconds(1.2f);
            yield return Screenshot("08-client-tower-in-hand");
            AimAt(View.Latest.Monster(mine).Position + new Vector2(0f, -20f));
            yield return WaitSeconds(0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.ActiveThrowCount > 0, 3f, "the client's tower flies");
            yield return WaitSeconds(0.4f);
            yield return Screenshot("09-client-tower-flying");
            yield return WaitSeconds(3f);
        }
    }
}
#endif
