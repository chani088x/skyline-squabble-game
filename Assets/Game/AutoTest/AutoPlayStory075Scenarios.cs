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
    /// Story 075: snacks rise from the ground during a match. Alone: the first rises on a road or open
    /// ground, the map shows it only when near, walking over it puts it in the pouch, E eats it in a moment
    /// and heals by its size; at a quick pace there are never more than the most. In a LAN match the client
    /// picks one up and eats it, and the host's rules heal it.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        IEnumerator ItemsScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;

            // Snacks only: the weapons that rise with them since story 076 and the Ferris wheel ticket (story 087)
            // have their own scenarios.
            game.WeaponWeights = new[] { 0f, 0f };
            game.WheelTicketWeight = 0f;
            yield return StandInTheOpen();
            Vector2 aside = SimMe.Position;
            yield return WaitUntil(() => sim.GroundItems.Count >= 1, game.GroundItemFirstSeconds + 4f, "the first snack rises");
            if (sim.GroundItems.Count == 0)
            {
                yield break;
            }

            GroundItem item = sim.GroundItems[0];
            Check(OnRoadOrOpenGround(item.Position), "it rises on a road or open ground: " + item.Position);
            yield return WaitSeconds(0.8f);
            Transform body = View.GroundItems.BodyOf(item.Id);
            Check(body != null && (new Vector2(body.position.x, body.position.z) - item.Position).magnitude < 0.1f && body.position.y > 0.5f, "it is drawn where it is, risen out of the ground");

            // Up close, then over it: into the pouch.
            SimMe.Position = item.Position + new Vector2(0f, -14f);
            AimAt(item.Position);
            yield return WaitSeconds(0.8f);
            yield return Screenshot("01-snack-risen");
            _lookTarget = null;
            SimMe.Position = item.Position;
            yield return WaitUntil(() => SimMe.Pouch != MonsterState.NoItem, 1f, "picked the snack up");
            float heal = game.SnackHeals[SimMe.Pouch];
            yield return WaitSeconds(0.3f);
            Check(SimMe.Pouch == (int)item.Kind && !System.Linq.Enumerable.Contains(sim.GroundItems, item) && View.GroundItems.BodyOf(item.Id) == null, "walking over it put it in the pouch and took it off the ground");
            Check(IsShown("Hud_Pouch") && UiText("Hud_Pouch") == string.Format(Strings.PouchSnackFormat, Mathf.RoundToInt(heal)), "the HUD shows the snack in the pouch: " + UiText("Hud_Pouch"));
            yield return Screenshot("02-snack-in-the-pouch");

            // Eaten with E, in a moment.
            SimMe.Health = 40f;
            yield return PulseKey(Key.E);
            yield return WaitSeconds(0.15f);
            Check(SimMe.Action == MonsterAction.Eating && Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Pulling, "E starts eating, shown as the ring round the crosshair");
            yield return Screenshot("03-eating");
            yield return WaitSeconds(game.SnackEatSeconds + 0.3f);
            Check(Mathf.Abs(SimMe.Health - (40f + heal)) < 0.01f && SimMe.Pouch == MonsterState.NoItem && !IsShown("Hud_Pouch"), "eaten, it healed " + heal + ": " + SimMe.Health);

            // At a quick pace there are never more than the most.
            float interval = game.GroundItemIntervalSeconds;
            game.GroundItemIntervalSeconds = 0.3f;
            int most = 0;
            // The wait the last snack set (the usual interval) runs out first; then they come at the quick pace.
            float until = Time.realtimeSinceStartup + interval + 6f;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = aside;
                most = Mathf.Max(most, sim.GroundItems.Count);
                yield return null;
            }

            game.GroundItemIntervalSeconds = interval;
            Log("[items] at a quick pace the ground held at most " + most + " things");
            Check(most == game.GroundItemMax, "never more than " + game.GroundItemMax + " on the ground: " + most);
            Check(View.GroundItems.Items.Count == sim.GroundItems.Count, "the screen draws every one: " + View.GroundItems.Items.Count + " of " + sim.GroundItems.Count);
            yield return Screenshot("04-the-most");
        }

        /// <summary>True on a road, or inside a plaza or park block (the user, 2026-12-01: roads and open ground only).</summary>
        bool OnRoadOrOpenGround(Vector2 at)
        {
            float half = CityLayout.RoadWidth * 0.5f;
            if (Mathf.Abs(at.x - CityLayout.NearestRoad(at.x)) <= half || Mathf.Abs(at.y - CityLayout.NearestRoad(at.y)) <= half)
            {
                return true;
            }

            const int Middle = CityLayout.BlocksPerSide / 2;
            int i = Mathf.RoundToInt(at.x / CityLayout.Pitch) + Middle;
            int j = Mathf.RoundToInt(at.y / CityLayout.Pitch) + Middle;
            if (i < 0 || j < 0 || i >= CityLayout.BlocksPerSide || j >= CityLayout.BlocksPerSide)
            {
                return false;
            }

            DistrictKind district = Flow.Config.City.DistrictAt(i, j);
            return district == DistrictKind.Plaza || district == DistrictKind.Park;
        }

        IEnumerator ItemsNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return ItemsNetHost();
            }
            else
            {
                yield return ItemsNetClient();
            }
        }

        IEnumerator ItemsNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.WeaponWeights = new[] { 0f, 0f };
            game.WheelTicketWeight = 0f;
            int theirs = 1 - View.LocalSlot;
            MonsterState them = sim.Monsters[theirs];
            yield return WaitUntil(() => sim.GroundItems.Count >= 1, game.GroundItemFirstSeconds + 4f, "a snack rises");
            if (sim.GroundItems.Count == 0)
            {
                yield break;
            }

            GroundItem item = sim.GroundItems[0];
            Log("[items] host: snack " + item.Id + " " + item.Kind + " at " + item.Position);

            // Long enough for the client to draw it before it is taken: a spawn and a pickup in one frame of
            // the client's would never show it.
            yield return WaitSeconds(1.5f);
            float until = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < until && them.Pouch == MonsterState.NoItem)
            {
                them.Position = item.Position;
                yield return null;
            }

            Check(them.Pouch == (int)item.Kind, "the client's monster picked the snack up");
            float heal = game.SnackHeals[(int)item.Kind];
            them.Health = 40f;
            yield return WaitUntil(() => them.Health > 40f, 15f, "the client eats it");
            Log("[items] host: the client's monster went from 40 to " + them.Health.ToString("F0"));
            Check(Mathf.Abs(them.Health - (40f + heal)) < 0.01f && them.Pouch == MonsterState.NoItem, "the client's press of eat healed its monster " + heal);
            yield return Screenshot("05-host-after-the-client-ate");
            yield return WaitSeconds(3f);
        }

        IEnumerator ItemsNetClient()
        {
            int mine = View.LocalSlot;
            GroundItemsView items = View.GroundItems;
            yield return WaitUntil(() => items.Items.Count >= 1, Flow.Config.GroundItemFirstSeconds + 6f, "the host's snack shows on the client");
            if (items.Items.Count == 0)
            {
                yield break;
            }

            GroundItemsView.Shown first = items.Items[0];
            Log("[items] client: snack " + first.Id + " " + first.Kind + " at " + first.Position);
            Check(items.BodyOf(first.Id) != null, "the client draws the snack");
            yield return WaitUntil(() => View.Latest.Monster(mine).Pouch != MonsterState.NoItem, 15f, "the client's monster has the snack");
            yield return WaitSeconds(0.4f);
            Check(items.BodyOf(first.Id) == null && IsShown("Hud_Pouch"), "the snack left the ground and is in the client's pouch");
            yield return Screenshot("06-client-pouch");
            yield return WaitUntil(() => View.Latest.Monster(mine).Health < 50f, 5f, "the host hurts the client's monster");
            yield return PulseKey(Key.E);
            yield return WaitUntil(() => View.Latest.Monster(mine).Health > 40f, 4f, "eaten");
            Check(View.Latest.Monster(mine).Health > 40f && View.Latest.Monster(mine).Pouch == MonsterState.NoItem, "the client ate it and healed: " + View.Latest.Monster(mine).Health.ToString("F0"));
            yield return Screenshot("07-client-ate");
        }
    }
}
#endif
