#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 084: the rising sea, the world border (its finale went with story 089). Alone (the clock moved on by
    /// the test): the next circle is drawn as a line and counted down under the clock, the water rises to it, a
    /// monster in the water loses health without being stunned; at the last stage nothing opens and the wheel does
    /// not glow for a monster with no ticket; a raging monster's tower comes up only while the button is held; the
    /// last circle holds a tower or the wheel. The computer opponent heads into the dry circle. In a LAN match the
    /// client sees the line, the count and the water, and loses health in it.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>A point on the north-south road nearest <paramref name="point"/>, inside the ring road.</summary>
        static Vector2 OnRoad(Vector2 point)
        {
            return new Vector2(CityLayout.NearestRoad(point.x), Mathf.Clamp(point.y, -CityLayout.RingRoad, CityLayout.RingRoad));
        }

        /// <summary>The way from a circle's middle towards a point, or north when they are one.</summary>
        static Vector2 AwayFrom(Vector2 center, Vector2 point)
        {
            Vector2 away = point - center;
            return away.sqrMagnitude > 1f ? away.normalized : Vector2.up;
        }

        IEnumerator SeaScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            int risings = 0;
            View.EventRaised += simEvent => risings += simEvent.Kind == SimEventKind.SeaRising ? 1 : 0;

            Check(sim.Sea.Active && sim.Sea.Stage == 0 && sim.Sea.IsDry(SimMe.Position), "a timed match has a sea, the city still dry");
            Check(Ui.SeaRiseText.Length == 0, "no rise is counted down yet");

            // The first circle: a line on the ground ten seconds before the water rises, and the count under the clock.
            sim.SetSecondsLeft(99.5f);
            yield return WaitSeconds(0.6f);
            Check(View.Sea.NextShown, "the next circle's line is drawn");
            // Since story 103 the plate says the sea is coming, then the seconds.
            int.TryParse(Ui.SeaRiseText.Substring(Ui.SeaRiseText.LastIndexOf(' ') + 1), out int count);
            Check(count >= 8 && count <= 10 && Ui.SeaRiseText == string.Format(SkylineSquabble.App.Strings.SeaRisingFormat, count), "the seconds to the rise are counted down: '" + Ui.SeaRiseText + "'");
            Vector2 next = sim.Sea.NextCenter;
            Vector2 away = AwayFrom(next, SimMe.Position);
            SimMe.Position = OnRoad(next + (away * (sim.Sea.NextRadius - 22f)));
            AimAt(next + (AwayFrom(next, SimMe.Position) * (sim.Sea.NextRadius + 15f)));
            yield return WaitSeconds(1.2f);
            yield return Screenshot("01-next-circle");

            // The water rises towards it.
            sim.SetSecondsLeft(80f);
            yield return WaitSeconds(0.8f);
            Check(risings == 1 && sim.Sea.Stage == 1, "the first rise has begun");
            Check(Ui.SeaRiseText.Length == 0, "no count while the water rises");
            Vector2 center = sim.Sea.Center;
            SimMe.Position = OnRoad(center + (AwayFrom(center, SimMe.Position) * Mathf.Min(sim.Sea.Radius - 18f, 150f)));
            AimAt(center + (AwayFrom(center, SimMe.Position) * (sim.Sea.Radius + 10f)));
            yield return WaitSeconds(1.2f);
            yield return Screenshot("02-water-rising");

            // In the water a monster loses its damage each second, and is neither stunned nor pushed.
            sim.SetSecondsLeft(69f);
            yield return WaitSeconds(0.6f);
            center = sim.Sea.Center;
            Vector2 wet = OnRoad(center + (AwayFrom(center, Vector2.zero - center) * (sim.Sea.Radius + 25f)));
            if (sim.Sea.IsDry(wet))
            {
                wet = OnRoad(center - (AwayFrom(center, Vector2.zero) * (sim.Sea.Radius + 25f)));
            }

            SimMe.Position = wet;
            yield return WaitSeconds(0.2f);
            Check(!sim.Sea.IsDry(SimMe.Position), "the monster stands in the water at " + SimMe.Position);
            float before = SimMe.Health;
            float since = Time.realtimeSinceStartup;
            yield return WaitSeconds(2f);
            float lost = before - SimMe.Health;
            float rate = lost / (Time.realtimeSinceStartup - since);
            Log("[sea] in the water: " + lost.ToString("F1") + " in " + (Time.realtimeSinceStartup - since).ToString("F1") + " s");
            Check(rate > game.SeaDamagePerSecond * 0.7f && rate < game.SeaDamagePerSecond * 1.3f, "in the water it loses about " + game.SeaDamagePerSecond + " a second: " + rate.ToString("F1"));
            Check(SimMe.Action == MonsterAction.Free, "and is not stunned");
            AimAt(center);
            yield return WaitSeconds(0.4f);
            yield return Screenshot("03-in-the-water");
            SimMe.Health = game.MaxHealth;

            // The wave sweeping in, close: the second stage half way, the monster 35 m inside its front, looking at it.
            // The times are the config's (story 110 made each rise a fifth longer).
            SeaStage second = game.SeaStages[1];
            SeaStage last = game.SeaStages[game.SeaStages.Length - 1];
            sim.SetSecondsLeft(second.StartsAt - (second.Seconds * 0.5f));
            yield return WaitSeconds(0.6f);
            center = sim.Sea.Center;
            SimMe.Position = OnRoad(center + (AwayFrom(center, SimMe.Position) * Mathf.Max(5f, sim.Sea.Radius - 35f)));
            AimAt(center + (AwayFrom(center, SimMe.Position) * (sim.Sea.Radius + 10f)));
            yield return WaitSeconds(1.2f);
            Log("[sea] the wave is " + (sim.Sea.Radius - (SimMe.Position - center).magnitude).ToString("F0") + " m in front");
            yield return Screenshot("03b-wave-coming");
            SimMe.Health = game.MaxHealth;

            // The last stage (story 089: no finale any more): the wheel does not glow for a monster with no ticket.
            sim.SetSecondsLeft(last.StartsAt + 0.2f);
            yield return WaitSeconds(0.6f);
            Check(sim.Sea.Stage == game.SeaStages.Length && !View.Wheel.Glowing && !SimMe.HasWheelTicket, "the last stage begins and the wheel stays unlit with no ticket");

            // A raging monster's tower (story 089): letting go of the button stops its pull (story 084).
            SimMe.Health = game.RageHealth;
            int other = NearestTower(SimMe.Position);
            Check(other >= 0, "a tower stands");
            SimMe.Position = BesideBuilding(other);
            AimAt(View.Layout[other].Position);
            yield return WaitSeconds(0.6f);
            Check(SimMe.IsRaging, "the monster rages at " + game.RageHealth + " health");
            SetActionButton(true);
            yield return WaitSeconds(0.6f);
            bool pulling = SimMe.GrabTarget == other;
            SetActionButton(false);
            yield return WaitSeconds(0.3f);
            Check(pulling && SimMe.GrabTarget == MonsterState.NoBuilding && sim.Buildings[other].Phase == BuildingPhase.Standing, "letting go of the button stops a tower's pull");
            SimMe.Health = game.MaxHealth;

            // The last circle holds a tower or the wheel, once the water has reached it.
            sim.SetSecondsLeft(last.StartsAt - last.Seconds - 1f);
            yield return WaitSeconds(0.6f);
            center = sim.Sea.Center;
            float nearest = (WheelHome - center).magnitude;
            for (int i = 0; i < View.Layout.Length; i++)
            {
                if (View.Layout[i].Size == BuildingSize.Huge)
                {
                    nearest = Mathf.Min(nearest, (View.Layout[i].Position - center).magnitude);
                }
            }

            Log("[sea] the last circle: " + center + " radius " + sim.Sea.Radius.ToString("F1") + ", a tower or the wheel " + nearest.ToString("F1") + " m from its middle");
            Check(Mathf.Abs(sim.Sea.Radius - game.SeaStages[game.SeaStages.Length - 1].Radius) < 0.5f && nearest <= sim.Sea.Radius, "the last circle holds a tower or the wheel");
            SimMe.Health = game.MaxHealth;
            SimMe.Position = OnRoad(center + new Vector2(0f, -sim.Sea.Radius * 0.6f));
            AimAt(center + new Vector2(0f, sim.Sea.Radius + 20f));
            yield return WaitSeconds(1.2f);
            yield return Screenshot("06-last-circle");
            _lookTarget = null;
        }

        IEnumerator SeaAiScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;

            // The first circle shown; the opponent far outside it, the player kept whole far off.
            sim.SetSecondsLeft(99.5f);
            yield return WaitSeconds(0.3f);
            Vector2 next = sim.Sea.NextCenter;
            float radius = sim.Sea.NextRadius;
            // Out towards the middle of the city, so the way in is over land; the player out the other way.
            Vector2 inward = AwayFrom(next, Vector2.zero);
            Vector2 farOut = OnRoad(next + (inward * (radius + 40f)));
            SimFoe.Position = farOut;
            Vector2 mePlace = OnRoad(next - (inward * (radius + 40f)));
            float start = (SimFoe.Position - next).magnitude;
            Log("[sea-ai] the opponent starts " + start.ToString("F0") + " m from the next circle's middle (radius " + radius.ToString("F0") + ")");
            float until = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < until && (SimFoe.Position - sim.Sea.NextCenter).magnitude > sim.Sea.NextRadius - 2f)
            {
                SimMe.Health = game.MaxHealth;
                SimMe.Position = mePlace;
                yield return null;
            }

            float end = (SimFoe.Position - sim.Sea.NextCenter).magnitude;
            Check(start > radius && end <= sim.Sea.NextRadius - 2f, "the computer opponent went into the dry circle: " + start.ToString("F0") + " m -> " + end.ToString("F0") + " m");
            yield return Screenshot("07-ai-heads-in");

            _lookTarget = null;
        }

        IEnumerator SeaNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return SeaNetHost();
            }
            else
            {
                yield return SeaNetClient();
            }
        }

        IEnumerator SeaNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            yield return WaitSeconds(1f);

            // The next circle shown, then the first rise done; the client's monster put in the water for a while.
            sim.SetSecondsLeft(99.5f);
            yield return WaitSeconds(4f);
            sim.SetSecondsLeft(69f);
            yield return WaitSeconds(0.5f);
            Vector2 center = sim.Sea.Center;
            Vector2 wet = OnRoad(center - (AwayFrom(center, Vector2.zero) * (sim.Sea.Radius + 25f)));
            if (sim.Sea.IsDry(wet))
            {
                wet = OnRoad(center + (AwayFrom(center, Vector2.zero) * (sim.Sea.Radius + 25f)));
            }

            them.Position = wet;
            SimMe.Position = OnRoad(center);
            float before = them.Health;
            yield return WaitSeconds(4f);
            Check(them.Health < before - 6f, "the client's monster lost health in the water: " + before.ToString("F0") + " -> " + them.Health.ToString("F0"));

            yield return WaitSeconds(3f);
        }

        IEnumerator SeaNetClient()
        {
            int mine = View.LocalSlot;
            _seaHurtsMine = 0;
            View.EventRaised += RecordSeaHurt;
            yield return WaitUntil(() => View.Latest.SeaActive && View.Latest.SeaNextRadius > 0f, 20f, "the next circle shown");
            yield return WaitSeconds(0.6f);
            Check(View.Sea.NextShown && Ui.SeaRiseText.Length > 0, "the client draws the line and counts down: '" + Ui.SeaRiseText + "'");
            yield return Screenshot("09-client-next-circle");

            yield return WaitUntil(() => View.Latest.SeaStage >= 1 && !View.Latest.IsDry(View.Latest.Monster(mine).Position), 20f, "in the water");
            float before = View.Latest.Monster(mine).Health;
            yield return WaitSeconds(1.5f);
            float after = View.Latest.Monster(mine).Health;
            Check(after < before, "the client sees its health go down in the water: " + before.ToString("F0") + " -> " + after.ToString("F0"));
            Check(View.Sea.ShownRadius > 0f, "the client draws the water");

            // Story 123: the host tells the client what the sea took, and the client shows it as a number.
            int told = _seaHurtsMine;
            yield return WaitUntil(() => _seaHurtsMine > told, 3f, "the client is told what the sea took");
            string number = "-" + Mathf.RoundToInt(Flow.Config.SeaDamagePerSecond * Flow.Config.SeaHurtNoteSeconds);
            Check(Ui.LastPopupText == number && SameColour(Ui.LastHitNumberColour, HitNumbers.TakenColour), "and shows it as a red number: '" + Ui.LastPopupText + "'");
            Check(Ui.HitBorderAlpha > 0f, "with the border up");
            View.EventRaised -= RecordSeaHurt;
            yield return Screenshot("10-client-in-the-water");

            // Stays in the match until the host has checked the water's damage (a client that leaves ends the match).
            yield return WaitSeconds(6f);
            _lookTarget = null;
        }
    }
}
#endif
